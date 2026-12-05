using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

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

    public bool EnableClaude { get; set; } = true;
    public bool EnableCopilot { get; set; } = true;
    public bool EnableCursor { get; set; } = true;
    public bool EnableCodex { get; set; } = true;
    public bool EnableGemini { get; set; } = true;

    // Optional manual fallbacks
    [JsonIgnore] public string? GitHubPat { get; set; }
    [JsonIgnore] public string? GeminiApiKey { get; set; }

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
                var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                using var doc = JsonDocument.Parse(json);
                // Migrate legacy plaintext secrets on the next save.
                bool migrated = doc.RootElement.TryGetProperty("GitHubPat", out var oldPat) || doc.RootElement.TryGetProperty("GeminiApiKey", out _);
                if (oldPat.ValueKind == JsonValueKind.String) settings.GitHubPat = oldPat.GetString();
                if (doc.RootElement.TryGetProperty("GeminiApiKey", out var oldKey) && oldKey.ValueKind == JsonValueKind.String) settings.GeminiApiKey = oldKey.GetString();
                try
                {
                    string secretPath = Path.Combine(SettingsDir, "secrets.bin");
                    if (File.Exists(secretPath))
                    {
                        var secrets = JsonSerializer.Deserialize<Secrets>(ProtectedData.Unprotect(
                            File.ReadAllBytes(secretPath), Encoding.UTF8.GetBytes("AiUsageTray"), DataProtectionScope.CurrentUser));
                        if (secrets is not null) { settings.GitHubPat = secrets.GitHubPat; settings.GeminiApiKey = secrets.GeminiApiKey; }
                    }
                }
                catch { /* Keep migrated legacy values or continue without unavailable secrets. */ }
                if (migrated) settings.Save();
                return settings;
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
        var tempPath = SettingsPath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsPath, true);
        var secretBytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new Secrets(GitHubPat, GeminiApiKey)),
            Encoding.UTF8.GetBytes("AiUsageTray"), DataProtectionScope.CurrentUser);
        var secretPath = Path.Combine(SettingsDir, "secrets.bin");
        var secretTemp = secretPath + ".tmp";
        File.WriteAllBytes(secretTemp, secretBytes);
        File.Move(secretTemp, secretPath, true);
    }

    private sealed record Secrets(string? GitHubPat, string? GeminiApiKey);
}
