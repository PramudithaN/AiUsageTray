using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public sealed class CodexUsageProvider(HttpClient http, IBrowserCookieReader? cookieReader = null) : IUsageProvider
{
    private readonly IBrowserCookieReader _cookieReader = cookieReader ?? NullBrowserCookieReader.Instance;
    public string Id => "codex";
    public string DisplayName => "Codex / ChatGPT";

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableCodex)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string sessionsDir = Path.Combine(home, ".codex", "sessions");

        // 1. Check ~/.codex/sessions/**/*.jsonl for latest rate_limits / token_count event
        if (Directory.Exists(sessionsDir))
        {
            var latest = TryReadLatestCodexRateLimit(sessionsDir);
            if (latest is not null) return latest;
        }

        // 2. Check manual or chatgpt.com session cookie
        string? sessionToken = !string.IsNullOrWhiteSpace(settings.ChatGptSessionToken)
            ? settings.ChatGptSessionToken.Trim()
            : settings.UseBrowserCookies
                ? _cookieReader.GetCookieValue("chatgpt.com", "__Secure-next-auth.session-token")
                : null;

        if (!string.IsNullOrWhiteSpace(sessionToken))
        {
            var webResult = await TryFetchChatGptAccountCheckAsync(sessionToken, ct);
            if (webResult is not null) return webResult;
        }

        return new ProviderUsage
        {
            Id = Id,
            DisplayName = DisplayName,
            UsageSummary = "No Codex session logs or ChatGPT cookie found",
            SetupHint = "Sign in to ChatGPT or use Codex at least once so local rate-limit data is recorded.",
            Status = ProviderStatus.NotConfigured
        };
    }

    private ProviderUsage? TryReadLatestCodexRateLimit(string sessionsDir)
    {
        try
        {
            var latestFile = Directory.EnumerateFiles(sessionsDir, "*.jsonl", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (latestFile is null) return null;

            double? primaryPct = null;
            double? secondaryPct = null;
            string primaryLabel = "5h";
            string secondaryLabel = "7d";
            DateTimeOffset? resetsAt = null;
            DateTimeOffset? secondaryReset = null;

            foreach (var line in ReadLinesShared(latestFile).AsEnumerable().Reverse())
            {
                if (!line.Contains("rate_limits", StringComparison.Ordinal)) continue;
                using var doc = JsonDocument.Parse(line);
                if (!doc.RootElement.TryGetProperty("payload", out var payload) ||
                    payload.ValueKind != JsonValueKind.Object) continue;
                if (!payload.TryGetProperty("rate_limits", out var rl) ||
                    rl.ValueKind != JsonValueKind.Object) continue;

                if (rl.TryGetProperty("primary", out var p) &&
                    p.ValueKind == JsonValueKind.Object &&
                    p.TryGetProperty("used_percent", out var pPct) &&
                    pPct.ValueKind == JsonValueKind.Number)
                {
                    primaryPct = pPct.GetDouble();
                    if (p.TryGetProperty("window_minutes", out var wProp) && wProp.ValueKind == JsonValueKind.Number)
                    {
                        primaryLabel = FormatWindowLabel(wProp.GetInt32());
                    }
                    if (p.TryGetProperty("resets_at", out var rProp) && rProp.ValueKind == JsonValueKind.Number)
                    {
                        resetsAt = DateTimeOffset.FromUnixTimeSeconds(rProp.GetInt64());
                    }
                }
                if (rl.TryGetProperty("secondary", out var s) &&
                    s.ValueKind == JsonValueKind.Object &&
                    s.TryGetProperty("used_percent", out var sPct) &&
                    sPct.ValueKind == JsonValueKind.Number)
                {
                    secondaryPct = sPct.GetDouble();
                    if (s.TryGetProperty("window_minutes", out var swProp) && swProp.ValueKind == JsonValueKind.Number)
                    {
                        secondaryLabel = FormatWindowLabel(swProp.GetInt32());
                    }
                    if (s.TryGetProperty("resets_at", out var srProp) && srProp.ValueKind == JsonValueKind.Number)
                        secondaryReset = DateTimeOffset.FromUnixTimeSeconds(srProp.GetInt64());
                }
                if (primaryPct.HasValue || secondaryPct.HasValue) break;
            }

            if (primaryPct is null && secondaryPct is null) return null;

            var buckets = new List<QuotaBucket>();
            if (primaryPct.HasValue) buckets.Add(new QuotaBucket(primaryLabel, primaryPct.Value, resetsAt));
            if (secondaryPct.HasValue) buckets.Add(new QuotaBucket(secondaryLabel, secondaryPct.Value, secondaryReset));

            double maxPct = Math.Max(primaryPct ?? 0, secondaryPct ?? 0);
            string summary = string.Join(" · ", buckets.Select(b => $"{b.Label}: {b.UsedPercentage:0}%"));
            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = "Codex",
                UsedPercentage = maxPct,
                Buckets = buckets,
                UsageSummary = summary,
                Source = "Codex Local Logs",
                ResetsAt = resetsAt,
                Status = maxPct >= 95 ? ProviderStatus.Critical
                    : maxPct >= 80 ? ProviderStatus.Warning
                    : ProviderStatus.Ok
            };
        }
        catch
        {
            return null;
        }
    }

    private static string FormatWindowLabel(int minutes) => minutes switch
    {
        <= 360 => $"{Math.Max(1, minutes / 60)}h",
        <= 10080 => $"{Math.Max(1, minutes / 1440)}d",
        _ => "30d"
    };

    private static List<string> ReadLinesShared(string path)
    {
        var lines = new List<string>();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        const int tailLimit = 1024 * 1024;
        bool partialHead = fs.Length > tailLimit;
        if (partialHead) fs.Seek(-tailLimit, SeekOrigin.End);
        using var reader = new StreamReader(fs);
        if (partialHead) reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }
        return lines;
    }

    private async Task<ProviderUsage?> TryFetchChatGptAccountCheckAsync(string sessionToken, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://chatgpt.com/api/auth/session");
            req.Headers.Add("Cookie", $"__Secure-next-auth.session-token={sessionToken}");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            string email = doc.RootElement.TryGetProperty("user", out var u) && u.TryGetProperty("email", out var e)
                ? e.GetString() ?? "Signed in"
                : "Signed in";

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = "ChatGPT Web",
                UsedPercentage = null,
                UsageSummary = $"Connected ({email})",
                Source = "Browser Cookie",
                Status = ProviderStatus.Ok
            };
        }
        catch
        {
            return null;
        }
    }
}
