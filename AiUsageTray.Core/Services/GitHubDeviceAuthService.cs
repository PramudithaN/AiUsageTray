using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace AiUsageTray.Services;

public sealed record GitHubDeviceCode(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    int ExpiresInSeconds,
    int IntervalSeconds);

public static class GitHubDeviceAuthService
{
    public const string ClientId = "Ov23liJzOMnCwAcDcbIt";

    public static async Task<GitHubDeviceCode> StartDeviceFlowAsync(HttpClient client, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/device/code");
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["scope"] = "read:user"
        });

        using var resp = await client.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStreamAsync(ct));
        var root = doc.RootElement;

        string deviceCode = root.GetProperty("device_code").GetString()
            ?? throw new InvalidOperationException("Missing device_code from GitHub.");
        string userCode = root.GetProperty("user_code").GetString()
            ?? throw new InvalidOperationException("Missing user_code from GitHub.");
        string verificationUri = root.TryGetProperty("verification_uri", out var uriProp)
            ? uriProp.GetString() ?? "https://github.com/login/device"
            : "https://github.com/login/device";
        int expiresIn = root.TryGetProperty("expires_in", out var expProp) ? expProp.GetInt32() : 900;
        int interval = root.TryGetProperty("interval", out var intProp) ? intProp.GetInt32() : 5;

        return new GitHubDeviceCode(deviceCode, userCode, verificationUri, expiresIn, Math.Max(5, interval));
    }

    public static async Task<string> PollForTokenAsync(HttpClient client, GitHubDeviceCode device, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(device.ExpiresInSeconds);
        int intervalSeconds = device.IntervalSeconds;

        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), ct);

            using var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = ClientId,
                ["device_code"] = device.DeviceCode,
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code"
            });

            using var resp = await client.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStreamAsync(ct));
            var root = doc.RootElement;

            if (root.TryGetProperty("access_token", out var tokenProp) &&
                tokenProp.GetString() is { Length: > 0 } token)
            {
                return token;
            }

            if (root.TryGetProperty("error", out var errProp))
            {
                string? err = errProp.GetString();
                switch (err)
                {
                    case "authorization_pending":
                        continue;
                    case "slow_down":
                        intervalSeconds += 5;
                        continue;
                    case "expired_token":
                        throw new InvalidOperationException("Sign-in code expired. Please try again.");
                    case "access_denied":
                        throw new InvalidOperationException("GitHub authorization was cancelled.");
                    default:
                        string desc = root.TryGetProperty("error_description", out var d) ? d.GetString() ?? err ?? "OAuth error" : err ?? "OAuth error";
                        throw new InvalidOperationException(desc);
                }
            }
        }

        throw new InvalidOperationException("GitHub sign-in timed out. Please try again.");
    }
}
