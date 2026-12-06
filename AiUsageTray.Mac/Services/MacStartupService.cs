using System.Security;
using AiUsageTray.Services;

namespace AiUsageTray.Mac.Services;

public sealed class MacStartupService : IStartupService
{
    private const string Label = "com.pramudithan.aiusagetray";

    private static string PlistPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", $"{Label}.plist");

    public bool IsEnabled() => File.Exists(PlistPath);

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;

            Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);
            string escapedExe = SecurityElement.Escape(exePath);
            string plist = $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key>
                    <string>{Label}</string>
                    <key>ProgramArguments</key>
                    <array>
                        <string>{escapedExe}</string>
                    </array>
                    <key>RunAtLoad</key>
                    <true/>
                </dict>
                </plist>
                """;
            File.WriteAllText(PlistPath, plist);
        }
        else if (File.Exists(PlistPath))
        {
            File.Delete(PlistPath);
        }
    }
}
