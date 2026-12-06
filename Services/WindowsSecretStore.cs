using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AiUsageTray.Models;

namespace AiUsageTray.Services;

public sealed class WindowsSecretStore : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AiUsageTray");

    public IReadOnlyDictionary<string, string?> LoadSecrets()
    {
        string secretPath = Path.Combine(AppSettings.SettingsDirectory, "secrets.bin");
        if (!File.Exists(secretPath)) return new Dictionary<string, string?>();

        byte[] decrypted = ProtectedData.Unprotect(
            File.ReadAllBytes(secretPath),
            Entropy,
            DataProtectionScope.CurrentUser);

        var dict = JsonSerializer.Deserialize<Dictionary<string, string?>>(decrypted);
        return dict ?? new Dictionary<string, string?>();
    }

    public void SaveSecrets(IReadOnlyDictionary<string, string?> secrets)
    {
        Directory.CreateDirectory(AppSettings.SettingsDirectory);
        byte[] secretBytes = ProtectedData.Protect(
            JsonSerializer.SerializeToUtf8Bytes(secrets),
            Entropy,
            DataProtectionScope.CurrentUser);

        string secretPath = Path.Combine(AppSettings.SettingsDirectory, "secrets.bin");
        string secretTemp = secretPath + ".tmp";
        File.WriteAllBytes(secretTemp, secretBytes);
        File.Move(secretTemp, secretPath, true);
    }
}
