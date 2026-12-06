using System.Diagnostics;

namespace AiUsageTray.Services;

internal static class MacKeychainHelper
{
    public static string? ReadGenericPassword(string service)
    {
        if (!OperatingSystem.IsMacOS()) return null;

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/security",
                ArgumentList = { "find-generic-password", "-s", service, "-w" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return null;
            string output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(2000);
            return proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }
}
