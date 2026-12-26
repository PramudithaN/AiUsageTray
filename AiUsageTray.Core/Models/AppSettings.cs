using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiUsageTray.Services;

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
    [JsonIgnore] public string? CursorSessionToken { get; set; }
    [JsonIgnore] public string? ClaudeSessionKey { get; set; }
    [JsonIgnore] public string? ChatGptSessionToken { get; set; }

    public static ISecretStore DefaultSecretStore { get; set; } = NullSecretStore.Instance;

    public static string SettingsDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiUsageTray");

    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load(ISecretStore? secretStore = null)
    {
        var store = secretStore ?? DefaultSecretStore;
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings) ?? new AppSettings();
                using var doc = JsonDocument.Parse(json);
                // Migrate legacy plaintext secrets on the next save.
                bool migrated = doc.RootElement.TryGetProperty("GitHubPat", out var oldPat) || doc.RootElement.TryGetProperty("GeminiApiKey", out _);
                if (oldPat.ValueKind == JsonValueKind.String) settings.GitHubPat = oldPat.GetString();
                if (doc.RootElement.TryGetProperty("GeminiApiKey", out var oldKey) && oldKey.ValueKind == JsonValueKind.String) settings.GeminiApiKey = oldKey.GetString();
                try
                {
                    var secrets = store.LoadSecrets();
                    if (secrets.TryGetValue(nameof(GitHubPat), out var pat) && !string.IsNullOrEmpty(pat)) settings.GitHubPat = pat;
                    if (secrets.TryGetValue(nameof(GeminiApiKey), out var key) && !string.IsNullOrEmpty(key)) settings.GeminiApiKey = key;
                    if (secrets.TryGetValue(nameof(CursorSessionToken), out var cursor) && !string.IsNullOrEmpty(cursor)) settings.CursorSessionToken = cursor;
                    if (secrets.TryGetValue(nameof(ClaudeSessionKey), out var claude) && !string.IsNullOrEmpty(claude)) settings.ClaudeSessionKey = claude;
                    if (secrets.TryGetValue(nameof(ChatGptSessionToken), out var chatgpt) && !string.IsNullOrEmpty(chatgpt)) settings.ChatGptSessionToken = chatgpt;
                }
                catch { /* Keep migrated legacy values or continue without unavailable secrets. */ }
                if (migrated) settings.Save(store);
                return settings;
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file
        }
        return new AppSettings();
    }

    public void Save(ISecretStore? secretStore = null)
    {
        var store = secretStore ?? DefaultSecretStore;
        Directory.CreateDirectory(SettingsDirectory);
        var json = JsonSerializer.Serialize(this, AppJsonContext.Default.AppSettings);
        var tempPath = SettingsPath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsPath, true);
        store.SaveSecrets(new Dictionary<string, string?>
        {
            [nameof(GitHubPat)] = GitHubPat,
            [nameof(GeminiApiKey)] = GeminiApiKey,
            [nameof(CursorSessionToken)] = CursorSessionToken,
            [nameof(ClaudeSessionKey)] = ClaudeSessionKey,
            [nameof(ChatGptSessionToken)] = ChatGptSessionToken
        });
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(Dictionary<string, string?>))]
public partial class AppJsonContext : JsonSerializerContext
{
}
