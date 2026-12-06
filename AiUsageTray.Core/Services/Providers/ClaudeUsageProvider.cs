using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public sealed class ClaudeUsageProvider(HttpClient http, IBrowserCookieReader? cookieReader = null) : IUsageProvider
{
    private readonly IBrowserCookieReader _cookieReader = cookieReader ?? NullBrowserCookieReader.Instance;
    private static readonly object TokenCacheLock = new();
    private static readonly Dictionary<string, (long Length, DateTime LastWriteUtc, long Tokens)> TokenCache = new(StringComparer.OrdinalIgnoreCase);
    public string Id => "claude";
    public string DisplayName => "Claude";

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableClaude)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string credPath = Path.Combine(home, ".claude", ".credentials.json");

        // 1. Try Claude Code OAuth credentials (~/.claude/.credentials.json or macOS Keychain)
        string? oauthJson = null;
        if (File.Exists(credPath))
        {
            try { oauthJson = await File.ReadAllTextAsync(credPath, ct); } catch { }
        }
        else if (OperatingSystem.IsMacOS())
        {
            oauthJson = MacKeychainHelper.ReadGenericPassword("Claude Code-credentials");
        }

        if (!string.IsNullOrWhiteSpace(oauthJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(oauthJson);
                if (doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth) &&
                    oauth.TryGetProperty("accessToken", out var tokenProp))
                {
                    string? token = tokenProp.GetString();
                    if (!string.IsNullOrWhiteSpace(token))
                    {
                        var result = await FetchOAuthUsageAsync(token, ct);
                        if (result is not null) return result;
                    }
                }
            }
            catch { /* Fall through to cookie / local logs */ }
        }

        // 2. Try manual or browser sessionKey cookie for claude.ai
        string? sessionKey = !string.IsNullOrWhiteSpace(settings.ClaudeSessionKey)
            ? settings.ClaudeSessionKey.Trim()
            : settings.UseBrowserCookies
                ? _cookieReader.GetCookieValue("claude.ai", "sessionKey")
                : null;
        if (!string.IsNullOrWhiteSpace(sessionKey))
        {
            var result = await FetchWebCookieUsageAsync(sessionKey, ct);
            if (result is not null) return result;
        }

        // 3. Fallback: local ~/.claude/projects/**/*.jsonl token count today
        string projectsDir = Path.Combine(home, ".claude", "projects");
        if (Directory.Exists(projectsDir))
        {
            long todayTokens = CountTodayLocalTokens(projectsDir);
            if (todayTokens > 0)
            {
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    PlanName = "Claude Code",
                    UsedPercentage = null,
                    UsageSummary = $"{todayTokens:N0} tokens today (local logs)",
                    Source = "Local Logs",
                    Status = ProviderStatus.Ok
                };
            }
        }

        return new ProviderUsage
        {
            Id = Id,
            DisplayName = DisplayName,
            UsageSummary = "No Claude Code credentials or browser session found",
            SetupHint = "Sign in to Claude in Chrome/Edge or run Claude Code to create local usage logs.",
            Status = ProviderStatus.NotConfigured
        };
    }

    private async Task<ProviderUsage?> FetchOAuthUsageAsync(string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("anthropic-beta", "oauth-2025-04-20");

        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        double? fiveHour = TryReadUtilization(doc.RootElement, "five_hour", out var fiveReset);
        double? sevenDay = TryReadUtilization(doc.RootElement, "seven_day", out var sevenReset);

        double maxPct = Math.Max(fiveHour ?? 0, sevenDay ?? 0);
        DateTimeOffset? reset = (fiveHour ?? 0) >= (sevenDay ?? 0) ? fiveReset : sevenReset;

        return new ProviderUsage
        {
            Id = Id,
            DisplayName = DisplayName,
            PlanName = "Claude Code / Pro",
            UsedPercentage = maxPct,
            UsageSummary = $"5h: {fiveHour?.ToString("0") ?? "--"}% · 7d: {sevenDay?.ToString("0") ?? "--"}%",
            Buckets = new[]
            {
                fiveHour.HasValue ? new QuotaBucket("5h", fiveHour.Value, fiveReset) : null,
                sevenDay.HasValue ? new QuotaBucket("7d", sevenDay.Value, sevenReset) : null
            }.OfType<QuotaBucket>().ToArray(),
            Source = "OAuth Usage API",
            ResetsAt = reset,
            Status = GetStatus(maxPct)
        };
    }

    private async Task<ProviderUsage?> FetchWebCookieUsageAsync(string sessionKey, CancellationToken ct)
    {
        using var orgReq = new HttpRequestMessage(HttpMethod.Get, "https://claude.ai/api/organizations");
        orgReq.Headers.Add("Cookie", $"sessionKey={sessionKey}");

        using var orgResp = await http.SendAsync(orgReq, ct);
        if (!orgResp.IsSuccessStatusCode) return null;

        using var orgDoc = JsonDocument.Parse(await orgResp.Content.ReadAsStringAsync(ct));
        if (orgDoc.RootElement.ValueKind != JsonValueKind.Array || orgDoc.RootElement.GetArrayLength() == 0)
            return null;

        string? orgId = orgDoc.RootElement[0].GetProperty("uuid").GetString();
        if (string.IsNullOrEmpty(orgId)) return null;

        using var usageReq = new HttpRequestMessage(HttpMethod.Get, $"https://claude.ai/api/organizations/{orgId}/usage");
        usageReq.Headers.Add("Cookie", $"sessionKey={sessionKey}");

        using var usageResp = await http.SendAsync(usageReq, ct);
        if (!usageResp.IsSuccessStatusCode) return null;

        using var usageDoc = JsonDocument.Parse(await usageResp.Content.ReadAsStringAsync(ct));
        double? fiveHour = TryReadUtilization(usageDoc.RootElement, "five_hour", out var fiveReset);
        double? sevenDay = TryReadUtilization(usageDoc.RootElement, "seven_day", out var sevenReset);

        double maxPct = Math.Max(fiveHour ?? 0, sevenDay ?? 0);
        DateTimeOffset? reset = (fiveHour ?? 0) >= (sevenDay ?? 0) ? fiveReset : sevenReset;

        return new ProviderUsage
        {
            Id = Id,
            DisplayName = DisplayName,
            PlanName = "Claude Web",
            UsedPercentage = maxPct,
            UsageSummary = $"5h: {fiveHour?.ToString("0") ?? "--"}% · 7d: {sevenDay?.ToString("0") ?? "--"}%",
            Buckets = new[]
            {
                fiveHour.HasValue ? new QuotaBucket("5h", fiveHour.Value, fiveReset) : null,
                sevenDay.HasValue ? new QuotaBucket("7d", sevenDay.Value, sevenReset) : null
            }.OfType<QuotaBucket>().ToArray(),
            Source = "Browser Cookie",
            ResetsAt = reset,
            Status = GetStatus(maxPct)
        };
    }

    private static double? TryReadUtilization(JsonElement root, string key, out DateTimeOffset? resetAt)
    {
        resetAt = null;
        if (!root.TryGetProperty(key, out var node) || node.ValueKind != JsonValueKind.Object)
            return null;

        if (node.TryGetProperty("resets_at", out var resetProp) && resetProp.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(resetProp.GetString(), out var parsed))
        {
            resetAt = parsed;
        }

        if (node.TryGetProperty("utilization", out var utilProp) && utilProp.TryGetDouble(out double util))
            return util;

        return null;
    }

    private static long CountTodayLocalTokens(string projectsDir)
    {
        long total = 0;
        var todayUtc = DateTime.UtcNow.Date;
        foreach (var file in Directory.EnumerateFiles(projectsDir, "*.jsonl", SearchOption.AllDirectories))
        {
            if (File.GetLastWriteTimeUtc(file) < todayUtc) continue;
            var info = new FileInfo(file);
            lock (TokenCacheLock)
            {
                if (TokenCache.TryGetValue(file, out var cached) && cached.Length == info.Length && cached.LastWriteUtc == info.LastWriteTimeUtc)
                {
                    total += cached.Tokens;
                    continue;
                }
            }
            long fileTotal = 0;
            try
            {
                foreach (var line in File.ReadLines(file))
                {
                    if (!line.Contains("\"usage\"")) continue;
                    using var doc = JsonDocument.Parse(line);
                    if (doc.RootElement.TryGetProperty("message", out var msg) &&
                        msg.TryGetProperty("usage", out var usage))
                    {
                        if (usage.TryGetProperty("input_tokens", out var inp)) fileTotal += inp.GetInt64();
                        if (usage.TryGetProperty("output_tokens", out var outp)) fileTotal += outp.GetInt64();
                    }
                }
            }
            catch { }
            lock (TokenCacheLock) TokenCache[file] = (info.Length, info.LastWriteTimeUtc, fileTotal);
            total += fileTotal;
        }
        return total;
    }

    private static ProviderStatus GetStatus(double pct) =>
        pct >= 95 ? ProviderStatus.Critical : pct >= 80 ? ProviderStatus.Warning : ProviderStatus.Ok;
}
