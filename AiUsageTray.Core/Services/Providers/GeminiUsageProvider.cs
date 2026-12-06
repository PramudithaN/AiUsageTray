using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AiUsageTray.Models;
using Microsoft.Data.Sqlite;

namespace AiUsageTray.Services.Providers;

public sealed partial class GeminiUsageProvider : IUsageProvider
{
    private readonly HttpClient http;
    private readonly HttpClient antigravityHttp;
    private readonly string daemonDirectory;

    public GeminiUsageProvider(HttpClient http, HttpClient antigravityHttp)
        : this(http, antigravityHttp, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity", "daemon"))
    {
    }

    internal GeminiUsageProvider(HttpClient http, HttpClient antigravityHttp, string daemonDirectory)
    {
        this.http = http;
        this.antigravityHttp = antigravityHttp;
        this.daemonDirectory = daemonDirectory;
    }

    public string Id => "gemini";
    public string DisplayName => "Antigravity / Gemini";

    [GeneratedRegex(@"[A-Za-z0-9+/=]{100,}")]
    private static partial Regex Base64RunRegex();

    [GeneratedRegex(@"(Gemini [0-9A-Za-z .()]+|Claude [0-9A-Za-z .()]+|GPT-OSS [0-9A-Za-z .()]+)")]
    private static partial Regex ModelNameRegex();

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
        => (await FetchManyAsync(settings, ct))[0];

    public async Task<IReadOnlyList<ProviderUsage>> FetchManyAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableGemini)
        {
            return [new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" }];
        }

        var (liveUsages, failure) = await FetchAntigravityAsync(ct);
        if (liveUsages.Count > 0) return liveUsages;

        var fallback = await FetchFallbackAsync(settings, ct);
        if (failure is not null)
        {
            fallback = new ProviderUsage
            {
                Id = fallback.Id, DisplayName = fallback.DisplayName, PlanName = fallback.PlanName,
                UsedPercentage = fallback.UsedPercentage, UsageSummary = fallback.UsageSummary,
                Source = fallback.Source, ResetsAt = fallback.ResetsAt,
                Status = fallback.Status == ProviderStatus.NotConfigured ? ProviderStatus.Error : fallback.Status,
                ErrorMessage = failure
            };
        }
        return [fallback];
    }

    private async Task<ProviderUsage> FetchFallbackAsync(AppSettings settings, CancellationToken ct)
    {
        // Read the cached state before falling back to local session counts.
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
            catch (HttpRequestException ex)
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
            SetupHint = "Start Antigravity or add a Gemini API key in Settings.",
            Status = ProviderStatus.NotConfigured
        };
    }

    private sealed record Quota(string Pool, string Label, double Used, DateTimeOffset? Reset);

    private async Task<(IReadOnlyList<ProviderUsage> Usages, string? Failure)> FetchAntigravityAsync(CancellationToken ct)
    {
        if (!Directory.Exists(daemonDirectory)) return ([], null);

        string[] files;
        try
        {
            files = new DirectoryInfo(daemonDirectory).EnumerateFiles("hub_*.json")
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(8).Select(f => f.FullName).ToArray();
        }
        catch (IOException ex) { return ([], $"Cannot read Antigravity daemon metadata: {ex.Message}"); }
        catch (UnauthorizedAccessException ex) { return ([], $"Cannot read Antigravity daemon metadata: {ex.Message}"); }

        if (files.Length == 0) return ([], null);
        foreach (string file in files)
        {
            ct.ThrowIfCancellationRequested();
            JsonDocument info;
            try { info = JsonDocument.Parse(await File.ReadAllTextAsync(file, ct)); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            catch (JsonException) { continue; }

            using (info)
            {
                var root = info.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                if (root.TryGetProperty("pid", out var pidProp) &&
                    pidProp.ValueKind == JsonValueKind.Number &&
                    pidProp.TryGetInt32(out int pid) &&
                    !IsProcessRunning(pid))
                    continue;
                if (!TryString(root, "csrfToken", out var token) || token.Length > 512 ||
                    token.Any(c => c < 0x20 || c > 0x7e))
                    continue;

                foreach (var (scheme, portField) in new[] { ("http", "httpPort"), ("https", "httpsPort") })
                {
                    if (!root.TryGetProperty(portField, out var portValue) ||
                        portValue.ValueKind != JsonValueKind.Number ||
                        !portValue.TryGetInt32(out int port) || port is < 1 or > 65535) continue;

                    var quotas = new List<Quota>();
                    var summaryPools = new HashSet<string>();
                    foreach (string method in new[] { "RetrieveUserQuotaSummary", "GetUserStatus", "GetCommandModelConfigs" })
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Post,
                            $"{scheme}://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}");
                        request.Headers.TryAddWithoutValidation("X-Codeium-Csrf-Token", token);
                        request.Headers.TryAddWithoutValidation("Connect-Protocol-Version", "1");
                        request.Content = new StringContent(
                            """{"metadata":{"ideName":"antigravity","extensionName":"antigravity","locale":"en","ideVersion":"unknown"}}""",
                            Encoding.UTF8, "application/json");
                        try
                        {
                            using var response = await antigravityHttp.SendAsync(request, ct);
                            if (!response.IsSuccessStatusCode) continue;
                            using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
                            var parsed = ParseQuotas(json.RootElement, method == "RetrieveUserQuotaSummary");
                            foreach (var quota in parsed)
                            {
                                // Prefer summary buckets over legacy model quotas for the same pool.
                                if (method == "RetrieveUserQuotaSummary" || !summaryPools.Contains(quota.Pool))
                                    quotas.Add(quota);
                            }
                            if (method == "RetrieveUserQuotaSummary")
                                summaryPools.UnionWith(parsed.Select(q => q.Pool));
                            if (quotas.Any(q => q.Pool == "gemini") &&
                                quotas.Any(q => q.Pool == "antigravity-claude")) break;
                        }
                        catch (HttpRequestException) { break; }
                        catch (JsonException) { }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { break; }
                    }

                    if (quotas.Count > 0)
                    {
                        return (quotas.GroupBy(q => q.Pool).Select(group =>
                        {
                            var distinctBuckets = group
                                .GroupBy(q => q.Label)
                                .Select(g => g.OrderByDescending(q => q.Used).First())
                                .OrderBy(q => q.Label.Contains("5h", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                                .ToList();

                            var mostUsed = distinctBuckets
                                .OrderByDescending(q => q.Used)
                                .ThenBy(q => q.Reset ?? DateTimeOffset.MaxValue)
                                .First();

                            string summary = string.Join(" · ", distinctBuckets.Select(q => $"{q.Label}: {q.Used:0}%"));
                            var bucketRecords = distinctBuckets
                                .Select(q => new QuotaBucket(q.Label, q.Used, q.Reset))
                                .ToArray();

                            return new ProviderUsage
                            {
                                Id = group.Key,
                                DisplayName = group.Key == "gemini" ? "Gemini Models" : "Claude & GPT Models",
                                PlanName = "Antigravity",
                                UsedPercentage = mostUsed.Used,
                                Buckets = bucketRecords,
                                UsageSummary = summary,
                                Source = "Antigravity live",
                                ResetsAt = mostUsed.Reset,
                                Status = mostUsed.Used >= 95 ? ProviderStatus.Critical :
                                    mostUsed.Used >= 80 ? ProviderStatus.Warning : ProviderStatus.Ok
                            };
                        }).OrderBy(u => u.Id == "gemini" ? 0 : 1).ToArray(), null);
                    }
                }
            }
        }
        return ([], "Antigravity local quota service was unavailable or returned no usable quota.");
    }

    private static List<Quota> ParseQuotas(JsonElement root, bool summary)
    {
        var result = new List<Quota>();
        if (root.ValueKind != JsonValueKind.Object) return result;
        if (summary)
        {
            if (root.TryGetProperty("response", out var response) && response.ValueKind == JsonValueKind.Object)
                root = response;
            if (!root.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
                return result;
            foreach (var group in groups.EnumerateArray())
            {
                if (group.ValueKind != JsonValueKind.Object ||
                    !TryString(group, "displayName", out var name) ||
                    !group.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
                    continue;
                string? pool = PoolForName(name);
                if (pool is null) continue;
                foreach (var bucket in buckets.EnumerateArray())
                {
                    if (bucket.ValueKind != JsonValueKind.Object) continue;
                    string label = TryString(bucket, "window", out var window) ? window :
                        TryString(bucket, "bucketId", out var id) ? id : "Quota";
                    var remaining = bucket.TryGetProperty("remaining", out var nested) && nested.ValueKind == JsonValueKind.Object
                        ? nested : bucket;
                    AddQuota(result, pool, label, remaining);
                }
            }
        }
        else
        {
            if (root.TryGetProperty("userStatus", out var status) && status.ValueKind == JsonValueKind.Object)
                root = status;
            if (root.TryGetProperty("cascadeModelConfigData", out var config) && config.ValueKind == JsonValueKind.Object)
                root = config;
            if (!root.TryGetProperty("clientModelConfigs", out var models) || models.ValueKind != JsonValueKind.Array)
                return result;
            foreach (var model in models.EnumerateArray())
            {
                if (model.ValueKind != JsonValueKind.Object) continue;
                if (!TryString(model, "label", out var name) && !TryString(model, "displayName", out name))
                    continue;
                string? pool = PoolForName(name);
                if (pool is not null && model.TryGetProperty("quotaInfo", out var quota))
                    AddQuota(result, pool, name, quota);
            }
        }
        return result;
    }

    private static string? PoolForName(string name) =>
        name.Contains("gemini", StringComparison.OrdinalIgnoreCase) ? "gemini" :
        name.Contains("claude", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("gpt", StringComparison.OrdinalIgnoreCase) ? "antigravity-claude" : null;

    private static void AddQuota(List<Quota> quotas, string pool, string label, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object ||
            !value.TryGetProperty("remainingFraction", out var fraction) ||
            fraction.ValueKind != JsonValueKind.Number || !fraction.TryGetDouble(out double remaining) ||
            !double.IsFinite(remaining) || remaining < 0 || remaining > 1) return;
        DateTimeOffset? reset = TryString(value, "resetTime", out var time) &&
            DateTimeOffset.TryParse(time, out var parsed) ? parsed : null;
        quotas.Add(new Quota(pool, label, (1 - remaining) * 100, reset));
    }

    private static bool IsProcessRunning(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryString(JsonElement value, string property, out string result)
    {
        result = string.Empty;
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(property, out var item) ||
            item.ValueKind != JsonValueKind.String) return false;
        result = item.GetString() ?? string.Empty;
        return result.Length > 0;
    }

    private ProviderUsage? TryReadAntigravityStateDb()
    {
        string dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Antigravity", "User", "globalStorage", "state.vscdb");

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
                    UsageSummary = $"Waiting for Antigravity · {sessions} session(s) today",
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
