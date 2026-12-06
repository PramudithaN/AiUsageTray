using System.Diagnostics;
using AiUsageTray.Services;

namespace AiUsageTray.Mac.Services;

public sealed class MacNotificationService : INotificationService
{
    public void ShowAlert(string title, string body)
    {
        if (!OperatingSystem.IsMacOS()) return;

        string escapedTitle = EscapeAppleScript(title);
        string escapedBody = EscapeAppleScript(body);
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "/usr/bin/osascript",
            ArgumentList = { "-e", $"display notification \"{escapedBody}\" with title \"{escapedTitle}\"" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        proc?.WaitForExit(2000);
    }

    private static string EscapeAppleScript(string input) =>
        input.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
