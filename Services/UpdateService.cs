using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace AiUsageTray.Services;

public sealed record UpdateInfo(
    string Tag,
    Version Version,
    string ReleaseUrl,
    string? AssetUrl,
    string? AssetName,
    string? ChecksumsUrl);

public sealed record UpdateCheckResult(
    bool IsSuccess,
    bool HasNoReleases,
    UpdateInfo? AvailableUpdate,
    string? ErrorMessage);

public sealed record DownloadProgress(
    long BytesReceived,
    long? TotalBytes,
    string Stage);

public static class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/PramudithaN/AiUsageTray/releases/latest";
    private const long MaxDownloadBytes = 350L * 1024 * 1024;
    private const int ErrorInsufficientBuffer = 122;

    public static bool IsPackagedApp { get; } = DetectPackagedApp();

    private static bool DetectPackagedApp()
    {
        try
        {
            uint length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            return result == 0 || result == ErrorInsufficientBuffer;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, char[]? packageFullName);

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? new Version(1, 0, 0) : Normalize(v);
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(HttpClient client, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.UserAgent.ParseAdd("AiUsageTray/1.0");
            using var resp = await client.SendAsync(req, ct);

            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false,
                    resp.StatusCode == System.Net.HttpStatusCode.NotFound,
                    null,
                    $"HTTP {(int)resp.StatusCode}");
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStreamAsync(ct));
            var root = doc.RootElement;

            string? tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            string htmlUrl = root.TryGetProperty("html_url", out var u) && u.GetString() is { Length: > 0 } s
                ? s
                : "https://github.com/PramudithaN/AiUsageTray/releases";

            if (string.IsNullOrWhiteSpace(tag) ||
                !Version.TryParse(tag.TrimStart('v', 'V'), out var parsed))
            {
                return new UpdateCheckResult(true, false, null, null);
            }

            var latest = Normalize(parsed);
            if (latest <= CurrentVersion)
            {
                return new UpdateCheckResult(true, false, null, null);
            }

            string expectedAsset = RuntimeInformation.OSArchitecture == Architecture.Arm64
                ? "AiUsageTray-win-arm64.exe"
                : "AiUsageTray-win-x64.exe";

            string? assetUrl = null;
            string? assetName = null;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    string? url = asset.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;

                    if (name.Equals(expectedAsset, StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        assetUrl = url;
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = url;
                    }
                }
            }

            return new UpdateCheckResult(
                true,
                false,
                new UpdateInfo(tag, latest, htmlUrl, assetUrl, assetName, checksumsUrl),
                null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new UpdateCheckResult(false, false, null, ex.Message);
        }
    }

#if STORE_BUILD
    public static Task DownloadAndInstallAsync(
        HttpClient client,
        UpdateInfo update,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default) =>
        Task.FromException(new InvalidOperationException("Updates are managed by the Microsoft Store."));
#else
    public static async Task DownloadAndInstallAsync(
        HttpClient client,
        UpdateInfo update,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (IsPackagedApp)
            throw new InvalidOperationException("Updates are managed by the Microsoft Store.");
        if (string.IsNullOrWhiteSpace(update.AssetUrl) ||
            string.IsNullOrWhiteSpace(update.AssetName) ||
            string.IsNullOrWhiteSpace(update.ChecksumsUrl))
        {
            throw new InvalidOperationException("Release is missing binary or checksum assets.");
        }

        if (Path.GetFileName(update.AssetName) != update.AssetName || update.AssetName.Contains('\\') || update.AssetName.Contains('/'))
            throw new InvalidOperationException("Invalid release asset name.");

        if (!IsTrustedHttpsUrl(update.AssetUrl) || !IsTrustedHttpsUrl(update.ChecksumsUrl))
        {
            throw new InvalidOperationException("Untrusted download URL.");
        }

        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
        {
            throw new InvalidOperationException("Cannot locate running executable path.");
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"AiUsageTray-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        string downloadedExe = Path.Combine(tempDir, update.AssetName);
        string checksumsPath = Path.Combine(tempDir, "SHA256SUMS.txt");

        try
        {
            progress?.Report(new DownloadProgress(0, null, "Fetching checksums"));
            await DownloadFileAsync(client, update.ChecksumsUrl, checksumsPath, null, ct);
            string? expectedHash = ParseExpectedHash(await File.ReadAllLinesAsync(checksumsPath, ct), update.AssetName);
            if (string.IsNullOrWhiteSpace(expectedHash))
                throw new InvalidOperationException($"Checksum entry for {update.AssetName} not found.");

            await DownloadFileAsync(client, update.AssetUrl, downloadedExe, progress, ct);
            progress?.Report(new DownloadProgress(1, 1, "Verifying"));
            string actualHash = await ComputeSha256Async(downloadedExe, ct);
            if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("SHA-256 verification failed for downloaded update.");

            string scriptPath = Path.Combine(tempDir, "apply-update.cmd");
            int pid = Environment.ProcessId;
            string script = $"""
            @echo off
            setlocal
            :waitloop
            tasklist /FI "PID eq {pid}" 2>nul | find /I "{pid}" >nul
            if not errorlevel 1 (
              timeout /t 1 /nobreak >nul
              goto waitloop
            )
            copy /y "{downloadedExe}" "{currentExe}" >nul
            if errorlevel 1 (
              rd /s /q "{tempDir}" >nul 2>&1
              exit /b 1
            )
            start "" "{currentExe}"
            rd /s /q "{tempDir}" >nul 2>&1
            """;

            await File.WriteAllTextAsync(scriptPath, script, ct);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch
        {
            try { Directory.Delete(tempDir, true); } catch { }
            throw;
        }
    }
#endif

    private static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static bool IsTrustedHttpsUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    private static async Task DownloadFileAsync(
        HttpClient client,
        string url,
        string destPath,
        IProgress<DownloadProgress>? progress,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("AiUsageTray/1.0");
        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        long? totalBytes = resp.Content.Headers.ContentLength;
        if (totalBytes > MaxDownloadBytes) throw new InvalidOperationException("Release asset exceeds the download size limit.");
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(destPath);

        byte[] buffer = new byte[81920];
        long totalRead = 0;
        long lastReported = 0;
        progress?.Report(new DownloadProgress(0, totalBytes, "Downloading"));

        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            if (totalRead + read > MaxDownloadBytes) throw new InvalidOperationException("Release asset exceeds the download size limit.");
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            totalRead += read;
            if (progress is not null && (totalRead - lastReported >= 65536 || (totalBytes.HasValue && totalRead >= totalBytes.Value)))
            {
                lastReported = totalRead;
                progress.Report(new DownloadProgress(totalRead, totalBytes, "Downloading"));
            }
        }
    }

    private static string? ParseExpectedHash(IEnumerable<string> lines, string fileName)
    {
        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            string[] parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].TrimStart('*').Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0];
            }
        }
        return null;
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct)
    {
        await using var stream = File.OpenRead(filePath);
        byte[] hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash);
    }
}
