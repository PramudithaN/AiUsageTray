using System.Diagnostics;
using System.Text.Json;
using AiUsageTray.Services;

namespace AiUsageTray.Mac.Services;

public sealed class MacSecretStore : ISecretStore
{
    private const string ServiceName = "AiUsageTray";
    private const string AccountName = "secrets";

    public IReadOnlyDictionary<string, string?> LoadSecrets()
    {
        if (!OperatingSystem.IsMacOS()) return new Dictionary<string, string?>();

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/security",
                ArgumentList = { "find-generic-password", "-s", ServiceName, "-a", AccountName, "-w" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return new Dictionary<string, string?>();
            string json = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(3000);
            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
            {
                return new Dictionary<string, string?>();
            }

            return JsonSerializer.Deserialize<Dictionary<string, string?>>(json)
                ?? new Dictionary<string, string?>();
        }
        catch
        {
            return new Dictionary<string, string?>();
        }
    }

    public void SaveSecrets(IReadOnlyDictionary<string, string?> secrets)
    {
        if (!OperatingSystem.IsMacOS()) return;

        try
        {
            string json = JsonSerializer.Serialize(secrets);
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/security",
                ArgumentList = { "add-generic-password", "-U", "-s", ServiceName, "-a", AccountName, "-w", json },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(3000);
        }
        catch
        {
            // Ignore keychain errors if unavailable
        }
    }
}
