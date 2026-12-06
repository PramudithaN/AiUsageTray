using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AiUsageTray.Services;

public sealed class WindowsBrowserCookieReader : IBrowserCookieReader
{
    public string? GetCookieValue(string hostSuffix, string cookieName) =>
        BrowserCookieReader.GetCookieValue(hostSuffix, cookieName);
}

/// <summary>
/// Best-effort Chromium cookie reader for Chrome &amp; Edge on Windows.
/// Uses DPAPI to unwrap Local State's AES key and AES-GCM for v10/v11 cookies.
/// </summary>
public static class BrowserCookieReader
{
    private static readonly string[] BrowserUserDataRoots =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\User Data"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\User Data")
    ];

    public static string? GetCookieValue(string hostSuffix, string cookieName)
    {
        foreach (var userDataRoot in BrowserUserDataRoots)
        {
            if (!Directory.Exists(userDataRoot)) continue;

            byte[]? masterKey = TryGetMasterKey(Path.Combine(userDataRoot, "Local State"));
            if (masterKey is null) continue;

            foreach (var profile in new[] { "Default", "Profile 1", "Profile 2", "Profile 3" })
            {
                var cookiesDb = Path.Combine(userDataRoot, profile, "Network", "Cookies");
                if (!File.Exists(cookiesDb))
                {
                    cookiesDb = Path.Combine(userDataRoot, profile, "Cookies");
                }
                if (!File.Exists(cookiesDb)) continue;

                var value = TryReadCookieFromDb(cookiesDb, masterKey, hostSuffix, cookieName);
                if (!string.IsNullOrEmpty(value)) return value;
            }
        }
        return null;
    }

    private static byte[]? TryGetMasterKey(string localStatePath)
    {
        try
        {
            if (!File.Exists(localStatePath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(localStatePath));
            if (!doc.RootElement.TryGetProperty("os_crypt", out var osCrypt)) return null;
            if (!osCrypt.TryGetProperty("encrypted_key", out var keyProp)) return null;

            byte[] raw = Convert.FromBase64String(keyProp.GetString() ?? string.Empty);
            // Strip "DPAPI" (5 bytes) prefix
            if (raw.Length <= 5) return null;
            byte[] encryptedKey = raw[5..];
            return ProtectedData.Unprotect(encryptedKey, null, DataProtectionScope.CurrentUser);
        }
        catch
        {
            return null;
        }
    }

    private static string? TryReadCookieFromDb(string dbPath, byte[] masterKey, string hostSuffix, string cookieName)
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"aiusagetray_cookies_{Guid.NewGuid():N}.db");
        try
        {
            using (var src = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(tempDb, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                src.CopyTo(dst);
            }

            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = tempDb,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            conn.Open();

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
            return DecryptChromiumCookie(encrypted, masterKey);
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

    private static string? DecryptChromiumCookie(byte[] encrypted, byte[] masterKey)
    {
        if (encrypted.Length < 3) return null;

        string prefix = Encoding.ASCII.GetString(encrypted, 0, 3);
        if (prefix is "v10" or "v11")
        {
            // v10/v11: 3-byte prefix + 12-byte nonce + ciphertext + 16-byte tag
            if (encrypted.Length < 3 + 12 + 16) return null;
            ReadOnlySpan<byte> nonce = encrypted.AsSpan(3, 12);
            ReadOnlySpan<byte> cipherAndTag = encrypted.AsSpan(15);
            ReadOnlySpan<byte> cipher = cipherAndTag[..^16];
            ReadOnlySpan<byte> tag = cipherAndTag[^16..];

            byte[] plaintext = new byte[cipher.Length];
            using var aes = new AesGcm(masterKey, 16);
            aes.Decrypt(nonce, cipher, tag, plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }

        // v20 uses Chrome App-Bound Encryption (not decryptable by external non-elevated processes)
        if (prefix == "v20") return null;

        try
        {
            byte[] unprotected = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(unprotected);
        }
        catch
        {
            return null;
        }
    }
}
