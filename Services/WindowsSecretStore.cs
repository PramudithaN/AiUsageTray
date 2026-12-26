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

        var dict = JsonSerializer.Deserialize(decrypted, AppJsonContext.Default.DictionaryStringString);
        if (dict is null) return new Dictionary<string, string?>();

        var result = new Dictionary<string, string?>(dict.Count);
        foreach (var kv in dict) result[kv.Key] = kv.Value;
        return result;
    }

    public void SaveSecrets(IReadOnlyDictionary<string, string?> secrets)
    {
        Directory.CreateDirectory(AppSettings.SettingsDirectory);
        var dict = new Dictionary<string, string>(secrets.Count);
        foreach (var kv in secrets)
        {
            if (kv.Value is not null) dict[kv.Key] = kv.Value;
        }
        byte[] secretBytes = ProtectedData.Protect(
            JsonSerializer.SerializeToUtf8Bytes(dict, AppJsonContext.Default.DictionaryStringString),
            Entropy,
            DataProtectionScope.CurrentUser);

        string secretPath = Path.Combine(AppSettings.SettingsDirectory, "secrets.bin");
        string secretTemp = secretPath + ".tmp";
        File.WriteAllBytes(secretTemp, secretBytes);
        File.Move(secretTemp, secretPath, true);
    }
}
