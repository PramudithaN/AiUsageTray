using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AiUsageTray.Services;
using Microsoft.Data.Sqlite;

namespace AiUsageTray.Mac.Services;

/// <summary>
/// Chromium cookie reader for macOS (Chrome, Edge, Brave, Arc).
/// Uses macOS Keychain Safe Storage passwords + PBKDF2 + AES-128-CBC for v10 cookies.
/// </summary>
public sealed class MacBrowserCookieReader : IBrowserCookieReader
{
    private static readonly (string RelativeRoot, string KeychainService)[] Browsers =
    [
        ("Google/Chrome", "Chrome Safe Storage"),
        ("Microsoft Edge", "Microsoft Edge Safe Storage"),
        ("BraveSoftware/Brave-Browser", "Brave Safe Storage"),
        ("Arc/User Data", "Arc Safe Storage")
    ];

    private static readonly byte[] Salt = "saltysalt"u8.ToArray();
    private static readonly byte[] Iv = Enumerable.Repeat((byte)' ', 16).ToArray();

    public string? GetCookieValue(string hostSuffix, string cookieName)
    {
        if (!OperatingSystem.IsMacOS()) return null;

        string appSupport = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support");

        foreach (var (relRoot, keychainService) in Browsers)
        {
            string userDataRoot = Path.Combine(appSupport, relRoot);
            if (!Directory.Exists(userDataRoot)) continue;

            string? password = ReadKeychainPassword(keychainService);
            if (string.IsNullOrEmpty(password)) continue;

            byte[] key = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                Salt,
                1003,
                HashAlgorithmName.SHA1,
                16);

            foreach (var profile in new[] { "Default", "Profile 1", "Profile 2", "Profile 3" })
            {
                string cookiesDb = Path.Combine(userDataRoot, profile, "Cookies");
                if (!File.Exists(cookiesDb)) continue;

                string? value = TryReadCookieFromDb(cookiesDb, key, hostSuffix, cookieName);
                if (!string.IsNullOrEmpty(value)) return value;
            }
        }

        return null;
    }

    private static string? ReadKeychainPassword(string service)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "/usr/bin/security",
                ArgumentList = { "find-generic-password", "-w", "-s", service },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc is null) return null;
            string output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(3000);
            return proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadCookieFromDb(string dbPath, byte[] key, string hostSuffix, string cookieName)
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"aiusagetray_cookies_{Guid.NewGuid():N}.db");
        try
        {
            File.Copy(dbPath, tempDb, overwrite: true);

            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = tempDb,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            conn.Open();

            int dbVersion = 0;
            try
            {
                using var verCmd = conn.CreateCommand();
                verCmd.CommandText = "SELECT value FROM meta WHERE key = 'version' LIMIT 1;";
                if (int.TryParse(verCmd.ExecuteScalar()?.ToString(), out int v)) dbVersion = v;
            }
            catch { }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT value, encrypted_value
                FROM cookies
                WHERE (host_key = $host OR host_key = $dotHost) AND name = $name
                ORDER BY last_access_utc DESC
                LIMIT 1;
                """;
            string domain = hostSuffix.TrimStart('.');
            cmd.Parameters.AddWithValue("$host", domain);
            cmd.Parameters.AddWithValue("$dotHost", $".{domain}");
            cmd.Parameters.AddWithValue("$name", cookieName);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;

            if (!reader.IsDBNull(0))
            {
                string plain = reader.GetString(0);
                if (!string.IsNullOrEmpty(plain)) return plain;
            }

            if (reader.IsDBNull(1)) return null;
            byte[] encrypted = (byte[])reader[1];
            return DecryptChromiumMacCookie(encrypted, key, dbVersion >= 24);
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static string? DecryptChromiumMacCookie(byte[] encrypted, byte[] key, bool stripHostHash)
    {
        if (encrypted.Length < 3) return null;
        string prefix = Encoding.ASCII.GetString(encrypted, 0, 3);
        if (prefix != "v10") return null;

        try
        {
            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = Iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var decryptor = aes.CreateDecryptor();
            byte[] decrypted = decryptor.TransformFinalBlock(encrypted, 3, encrypted.Length - 3);
            if (stripHostHash && decrypted.Length > 32)
            {
                return Encoding.UTF8.GetString(decrypted, 32, decrypted.Length - 32);
            }
            return Encoding.UTF8.GetString(decrypted);
        }
        catch
        {
            return null;
        }
    }
}
