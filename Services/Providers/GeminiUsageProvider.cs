using System.IO;
using System.Net.Http;
using System.Text.Json;
using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public sealed class GeminiUsageProvider(HttpClient http) : IUsageProvider
{
    public string Id => "gemini";
    public string DisplayName => "Gemini / Antigravity";

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableGemini)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string geminiDir = Path.Combine(home, ".gemini");

        // 1. Check Antigravity / Gemini CLI local directory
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

        // 2. Optional API Key connectivity check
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
            UsageSummary = "No ~/.gemini state or API key found",
            Status = ProviderStatus.NotConfigured
        };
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

        string tmpDir = Path.Combine(geminiDir, "tmp");
        if (Directory.Exists(tmpDir))
        {
            foreach (var file in Directory.EnumerateFiles(tmpDir, "*.json", SearchOption.AllDirectories))
            {
                if (File.GetLastWriteTimeUtc(file) >= today) count++;
            }
        }

        return count;
    }
}
