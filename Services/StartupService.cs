using Microsoft.Win32;
using Windows.ApplicationModel;

namespace AiUsageTray.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string AppName = "AiUsageTray";
    private const string StoreStartupTaskId = "AiUsageTrayStartup";

    public static async Task<bool> IsEnabledAsync()
    {
        if (UpdateService.IsPackagedApp)
        {
            try
            {
                var task = await StartupTask.GetAsync(StoreStartupTaskId);
                return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }
            catch
            {
                return false;
            }
        }

        return IsUnpackagedEnabled();
    }

    public static async Task<bool> SetEnabledAsync(bool enabled)
    {
        if (UpdateService.IsPackagedApp)
        {
            try
            {
                var task = await StartupTask.GetAsync(StoreStartupTaskId);
                if (enabled)
                {
                    var state = await task.RequestEnableAsync();
                    return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
                }

                task.Disable();
                return false;
            }
            catch
            {
                return false;
            }
        }

        SetUnpackagedEnabled(enabled);
        return enabled;
    }

    public static void EnsureUnpackagedPathSynced()
    {
        if (UpdateService.IsPackagedApp || IsDisabledByUserInStartupApproved()) return;

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key is null) return;

        string expected = $"\"{exePath}\"";
        string? current = key.GetValue(AppName) as string;
        if (!string.Equals(current, expected, StringComparison.OrdinalIgnoreCase))
        {
            key.SetValue(AppName, expected);
        }
    }

    private static bool IsUnpackagedEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        if (key?.GetValue(AppName) is null) return false;
        return !IsDisabledByUserInStartupApproved();
    }

    private static bool IsDisabledByUserInStartupApproved()
    {
        try
        {
            using var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable: false);
            if (approved?.GetValue(AppName) is byte[] data && data.Length > 0)
            {
                // Odd values (e.g. 0x03, 0x05, 0x07) indicate disabled in Task Manager / Startup Settings.
                return (data[0] & 1) == 1;
            }
        }
        catch
        {
            // Ignore registry read issues
        }

        return false;
    }

    private static void SetUnpackagedEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key is null) return;

        if (enabled)
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                key.SetValue(AppName, $"\"{exePath}\"");
            }

            try
            {
                using var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable: true);
                approved?.DeleteValue(AppName, throwOnMissingValue: false);
            }
            catch
            {
                // Ignore if StartupApproved key is absent or read-only
            }
        }
        else
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }
}
