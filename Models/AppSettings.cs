using System.IO;
using System.Text.Json;

namespace AiUsageTray.Models;

public sealed class AppSettings
{
    public int PollIntervalMinutes { get; set; } = 5;
    public bool EnableToastAlerts { get; set; } = true;
    public int WarningThresholdPercent { get; set; } = 80;
    public int CriticalThresholdPercent { get; set; } = 95;
    public bool RunAtStartup { get; set; } = false;
    public bool UseBrowserCookies { get; set; } = true;
    public bool ShowTaskbarPill { get; set; } = true;
    public bool ShowRemainingPercentage { get; set; } = false;
    public double? PillLeft { get; set; }
    public double? PillTop { get; set; }

    public bool EnableClaude { get; set; } = true;
    public bool EnableCopilot { get; set; } = true;
    public bool EnableCursor { get; set; } = true;
    public bool EnableCodex { get; set; } = true;
    public bool EnableGemini { get; set; } = true;

    // Optional manual fallbacks
    public string? GitHubPat { get; set; }
    public string? AnthropicApiKey { get; set; }
    public string? OpenAiApiKey { get; set; }
    public string? GeminiApiKey { get; set; }

    private static readonly string SettingsDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiUsageTray");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file
        }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(SettingsDir);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(SettingsPath, json);
    }
}
