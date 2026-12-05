using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using AiUsageTray.Models;
using Microsoft.Data.Sqlite;

namespace AiUsageTray.Services.Providers;

public sealed partial class GeminiUsageProvider(HttpClient http) : IUsageProvider
{
    public string Id => "gemini";
    public string DisplayName => "Antigravity / Gemini";

    [GeneratedRegex(@"[A-Za-z0-9+/=]{100,}")]
    private static partial Regex Base64RunRegex();

    [GeneratedRegex(@"(Gemini [0-9A-Za-z .()]+|Claude [0-9A-Za-z .()]+|GPT-OSS [0-9A-Za-z .()]+)")]
    private static partial Regex ModelNameRegex();

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableGemini)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        // 1. Read Antigravity's local state.vscdb (contains Gemini, Claude 4.6, and GPT-OSS quotas)
        var agyUsage = TryReadAntigravityStateDb();
        if (agyUsage is not null) return agyUsage;

        // 2. Fallback: ~/.gemini session count
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string geminiDir = Path.Combine(home, ".gemini");
        if (Directory.Exists(geminiDir))
        {
            int todaySessions = CountTodaySessions(geminiDir);
            bool hasOAuth = File.Exists(Path.Combine(geminiDir, "oauth_creds.json"));

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = hasOAuth ? "Gemini CLI / AGY" : "Local Gemini",
                UsedPercentage = null,
                UsageSummary = $"{todaySessions} active session(s) today",
                Source = "~/.gemini",
                Status = ProviderStatus.Ok
            };
        }

        // 3. Optional API Key connectivity check
        if (!string.IsNullOrWhiteSpace(settings.GeminiApiKey))
        {
            try
            {
                var url = $"https://generativelanguage.googleapis.com/v1beta/models?key={Uri.EscapeDataString(settings.GeminiApiKey.Trim())}";
                using var resp = await http.GetAsync(url, ct);
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    PlanName = "Gemini API",
                    UsedPercentage = null,
                    UsageSummary = resp.IsSuccessStatusCode ? "API Key Active" : $"API returned {(int)resp.StatusCode}",
                    Source = "Gemini API Key",
                    Status = resp.IsSuccessStatusCode ? ProviderStatus.Ok : ProviderStatus.Error
                };
            }
            catch (Exception ex)
            {
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    UsageSummary = "Error checking Gemini API",
                    Status = ProviderStatus.Error,
                    ErrorMessage = ex.Message
                };
            }
        }

        return new ProviderUsage
        {
            Id = Id,
            DisplayName = DisplayName,
            UsageSummary = "No Antigravity state or Gemini API key found",
            Status = ProviderStatus.NotConfigured
        };
    }

    private ProviderUsage? TryReadAntigravityStateDb()
    {
        string dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Antigravity\User\globalStorage\state.vscdb");

        if (!File.Exists(dbPath)) return null;

        try
        {
            using var conn = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM ItemTable WHERE key = 'antigravityUnifiedStateSync.userStatus' LIMIT 1;";
            var rawVal = cmd.ExecuteScalar()?.ToString();
            if (string.IsNullOrWhiteSpace(rawVal)) return null;

            byte[] outer = Convert.FromBase64String(rawVal);
            string outerAscii = Encoding.ASCII.GetString(outer);

            var models = new List<(string Name, double UsedPct, DateTimeOffset? ResetAt)>();
            string planName = outerAscii.Contains("g1-pro-tier", StringComparison.OrdinalIgnoreCase)
                ? "Google AI Pro"
                : outerAscii.Contains("g1-ultra-tier", StringComparison.OrdinalIgnoreCase)
                    ? "Google AI Ultra"
                    : "Antigravity";

            foreach (Match b64Match in Base64RunRegex().Matches(outerAscii))
            {
                byte[] inner;
                try { inner = Convert.FromBase64String(b64Match.Value); }
                catch { continue; }

                string innerAscii = Encoding.ASCII.GetString(inner);
                foreach (Match modelMatch in ModelNameRegex().Matches(innerAscii))
                {
                    string name = modelMatch.Value.Trim();
                    if (models.Any(m => m.Name == name)) continue;

                    int searchStart = modelMatch.Index + modelMatch.Length;
                    int searchLen = Math.Min(35, inner.Length - searchStart);
                    if (searchLen < 7) continue;

                    var slice = inner.AsSpan(searchStart, searchLen);
                    int marker = slice.IndexOf(new byte[] { 0x7A, 0x0D, 0x0D });
                    if (marker == -1 || marker + 7 > slice.Length) continue;

                    float remaining = BitConverter.ToSingle(slice.Slice(marker + 3, 4));
                    if (float.IsNaN(remaining) || remaining < 0f || remaining > 1.01f) continue;

                    double usedPct = Math.Clamp((1.0 - remaining) * 100.0, 0, 100);

                    DateTimeOffset? resetAt = null;
                    if (marker + 10 < slice.Length &&
                        slice[marker + 7] == 0x12 &&
                        slice[marker + 8] == 0x06 &&
                        slice[marker + 9] == 0x08)
                    {
                        long unixSec = ReadVarint(slice[(marker + 10)..]);
                        if (unixSec > 1_700_000_000)
                        {
                            resetAt = DateTimeOffset.FromUnixTimeSeconds(unixSec);
                        }
                    }

                    models.Add((name, usedPct, resetAt));
                }
            }

            if (models.Count == 0) return null;

            // If all reset timestamps in the cached snapshot are older than 24h, the local cache is stale
            bool isStale = models.All(m => m.ResetAt.HasValue && m.ResetAt.Value < DateTimeOffset.UtcNow.AddDays(-1));
            if (isStale)
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                int sessions = CountTodaySessions(Path.Combine(home, ".gemini"));
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    PlanName = planName,
                    UsedPercentage = null,
                    UsageSummary = $"{sessions} session(s) today · live quota in-app only",
                    Source = "Antigravity",
                    Status = ProviderStatus.Ok
                };
            }

            double maxClaude = models.Where(m => m.Name.StartsWith("Claude", StringComparison.OrdinalIgnoreCase))
                .Select(m => (double?)m.UsedPct).Max() ?? 0;
            double maxGemini = models.Where(m => m.Name.StartsWith("Gemini", StringComparison.OrdinalIgnoreCase))
                .Select(m => (double?)m.UsedPct).Max() ?? 0;
            double maxOverall = models.Max(m => m.UsedPct);

            var earliestReset = models
                .Where(m => m.UsedPct > 0 && m.ResetAt.HasValue)
                .Select(m => m.ResetAt)
                .OrderBy(r => r)
                .FirstOrDefault() ?? models.FirstOrDefault(m => m.ResetAt.HasValue).ResetAt;

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = planName,
                UsedPercentage = maxOverall,
                UsageSummary = $"Claude 4.6: {maxClaude:0}% · Gemini: {maxGemini:0}%",
                Source = "Antigravity State",
                ResetsAt = earliestReset,
                Status = maxOverall >= 95 ? ProviderStatus.Critical
                    : maxOverall >= 80 ? ProviderStatus.Warning
                    : ProviderStatus.Ok
            };
        }
        catch
        {
            return null;
        }
    }

    private static long ReadVarint(ReadOnlySpan<byte> bytes)
    {
        long result = 0;
        int shift = 0;
        foreach (byte b in bytes)
        {
            result |= (long)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return result;
    }

    private static int CountTodaySessions(string geminiDir)
    {
        var today = DateTime.UtcNow.Date;
        int count = 0;

        string brainDir = Path.Combine(geminiDir, "antigravity", "brain");
        if (Directory.Exists(brainDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(brainDir))
            {
                if (Directory.GetLastWriteTimeUtc(dir) >= today) count++;
            }
        }

        return count;
    }
}
