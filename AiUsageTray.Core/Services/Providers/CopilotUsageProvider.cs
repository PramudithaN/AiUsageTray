using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public sealed partial class CopilotUsageProvider(HttpClient http) : IUsageProvider
{
    public string Id => "copilot";
    public string DisplayName => "GitHub Copilot";

    [GeneratedRegex(@"oauth_token:\s*(\S+)")]
    private static partial Regex GhOAuthRegex();

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableCopilot)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        string? token = !string.IsNullOrWhiteSpace(settings.GitHubPat)
            ? settings.GitHubPat.Trim()
            : TryReadGhCliToken();

        if (string.IsNullOrWhiteSpace(token))
        {
            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                UsageSummary = "No GitHub CLI token or PAT configured",
                SetupHint = "Sign in with GitHub in Settings, or install and sign in with GitHub CLI.",
                Status = ProviderStatus.NotConfigured
            };
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/copilot_internal/user");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.UserAgent.ParseAdd("AiUsageTray/1.0");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    UsageSummary = $"GitHub API returned {(int)resp.StatusCode}",
                    Source = "GitHub API",
                    Status = ProviderStatus.Error,
                    ErrorMessage = resp.ReasonPhrase
                };
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            string plan = root.TryGetProperty("copilot_plan", out var planProp)
                ? planProp.GetString() ?? "Copilot"
                : "Copilot";

            DateTimeOffset? resetsAt = null;
            if (root.TryGetProperty("quota_reset_date_utc", out var resetProp) &&
                DateTimeOffset.TryParse(resetProp.GetString(), out var parsedReset))
            {
                resetsAt = parsedReset;
            }

            // Parse quota_snapshots.premium_interactions (or chat/completions)
            double? usedPct = null;
            string summary = "Active";

            if (root.TryGetProperty("quota_snapshots", out var snapshots) &&
                snapshots.TryGetProperty("premium_interactions", out var prem))
            {
                if (prem.TryGetProperty("unlimited", out var unlim) && unlim.GetBoolean())
                {
                    usedPct = 0;
                    summary = "Unlimited";
                }
                else if (prem.TryGetProperty("percent_remaining", out var remProp) &&
                         remProp.TryGetDouble(out double remainingPct))
                {
                    usedPct = Math.Clamp(100.0 - remainingPct, 0, 100);
                    int entitlement = prem.TryGetProperty("entitlement", out var ent) ? ent.GetInt32() : 0;
                    int remaining = prem.TryGetProperty("remaining", out var rem) ? rem.GetInt32() : 0;
                    summary = entitlement > 0
                        ? $"{entitlement - remaining} / {entitlement} premium reqs"
                        : $"{usedPct:0}% used";
                }
            }

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                PlanName = plan,
                UsedPercentage = usedPct,
                UsageSummary = summary,
                Source = string.IsNullOrWhiteSpace(settings.GitHubPat) ? "gh CLI Token" : "GitHub PAT",
                ResetsAt = resetsAt,
                Status = usedPct is >= 95 ? ProviderStatus.Critical
                    : usedPct is >= 80 ? ProviderStatus.Warning
                    : ProviderStatus.Ok
            };
        }
        catch (Exception ex)
        {
            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                UsageSummary = "Error fetching Copilot usage",
                Status = ProviderStatus.Error,
                ErrorMessage = ex.Message
            };
        }
    }

    private static string? TryReadGhCliToken()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GitHub CLI", "hosts.yml"),
            Path.Combine(home, ".config", "gh", "hosts.yml")
        ];

        foreach (string hostsPath in candidates)
        {
            if (!File.Exists(hostsPath)) continue;
            try
            {
                string text = File.ReadAllText(hostsPath);
                var match = GhOAuthRegex().Match(text);
                if (match.Success) return match.Groups[1].Value;
            }
            catch { }
        }

        if (OperatingSystem.IsMacOS())
        {
            return MacKeychainHelper.ReadGenericPassword("gh:github.com");
        }

        return null;
    }
}
