using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public sealed class CodexUsageProvider(HttpClient http) : IUsageProvider
{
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

        // 2. Check ~/.codex/auth.json or chatgpt.com session cookie
        string? sessionToken = settings.UseBrowserCookies
            ? BrowserCookieReader.GetCookieValue("chatgpt.com", "__Secure-next-auth.session-token")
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
            Status = ProviderStatus.NotConfigured
        };
    }

    private static ProviderUsage? TryReadLatestCodexRateLimit(string sessionsDir)
    {
        try
        {
            var latestFile = Directory.EnumerateFiles(sessionsDir, "*.jsonl", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (latestFile is null) return null;

            double? primaryPct = null;
            double? secondaryPct = null;
            DateTimeOffset? resetsAt = null;

            foreach (var line in File.ReadLines(latestFile).Reverse())
            {
                if (!line.Contains("rate_limits")) continue;
                using var doc = JsonDocument.Parse(line);
                if (!doc.RootElement.TryGetProperty("payload", out var payload)) continue;
                if (!payload.TryGetProperty("rate_limits", out var rl)) continue;

                if (rl.TryGetProperty("primary", out var p) && p.TryGetProperty("used_percent", out var pPct))
                {
                    primaryPct = pPct.GetDouble();
                    if (p.TryGetProperty("resets_at", out var rProp) && rProp.TryGetInt64(out long unix))
                    {
                        resetsAt = DateTimeOffset.FromUnixTimeSeconds(unix);
                    }
                }
                if (rl.TryGetProperty("secondary", out var s) && s.TryGetProperty("used_percent", out var sPct))
                {
                    secondaryPct = sPct.GetDouble();
                }
                break;
            }

            if (primaryPct is null && secondaryPct is null) return null;

            double maxPct = Math.Max(primaryPct ?? 0, secondaryPct ?? 0);
            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = "Codex CLI",
                UsedPercentage = maxPct,
                UsageSummary = $"5h: {primaryPct?.ToString("0") ?? "--"}% · 7d: {secondaryPct?.ToString("0") ?? "--"}%",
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
