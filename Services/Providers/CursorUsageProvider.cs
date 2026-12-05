using System.IO;
using System.Net.Http;
using System.Text.Json;
using AiUsageTray.Models;
using Microsoft.Data.Sqlite;

namespace AiUsageTray.Services.Providers;

public sealed class CursorUsageProvider(HttpClient http) : IUsageProvider
{
    public string Id => "cursor";
    public string DisplayName => "Cursor";

    public async Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct)
    {
        if (!settings.EnableCursor)
        {
            return new ProviderUsage { Id = Id, DisplayName = DisplayName, UsageSummary = "Disabled" };
        }

        string? sessionToken = settings.UseBrowserCookies
            ? BrowserCookieReader.GetCookieValue("cursor.com", "WorkosCursorSessionToken")
            : null;
        string source = "Browser Cookie";

        if (string.IsNullOrWhiteSpace(sessionToken))
        {
            string? localToken = TryReadCursorDbValue("cursorAuth/accessToken");
            if (!string.IsNullOrWhiteSpace(localToken))
            {
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    PlanName = "Cursor",
                    UsedPercentage = null,
                    UsageSummary = "Signed in locally (sign in at cursor.com for quota)",
                    Source = "Cursor IDE DB",
                    Status = ProviderStatus.Ok
                };
            }

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                UsageSummary = "Cursor not signed in locally or in browser",
                Status = ProviderStatus.NotConfigured
            };
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.cursor.com/api/usage");
            req.Headers.Add("Cookie", $"WorkosCursorSessionToken={sessionToken}");

            using var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    UsageSummary = $"Cursor API returned {(int)resp.StatusCode}",
                    Source = source,
                    Status = ProviderStatus.Error
                };
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            if (root.TryGetProperty("gpt-4", out var gpt4))
            {
                int used = gpt4.TryGetProperty("numRequests", out var u) ? u.GetInt32() : 0;
                int? max = gpt4.TryGetProperty("maxRequestUsage", out var m) && m.ValueKind == JsonValueKind.Number
                    ? m.GetInt32()
                    : null;

                double? pct = max is > 0 ? Math.Clamp((double)used / max.Value * 100.0, 0, 100) : null;
                DateTimeOffset? resetsAt = null;
                if (root.TryGetProperty("startOfMonth", out var som) && DateTimeOffset.TryParse(som.GetString(), out var start))
                {
                    resetsAt = start.AddMonths(1);
                }

                return new ProviderUsage
                {
                    Id = Id,
                    DisplayName = DisplayName,
                    PlanName = "Cursor Pro",
                    UsedPercentage = pct,
                    UsageSummary = max.HasValue ? $"{used} / {max} fast requests" : $"{used} requests",
                    Source = source,
                    ResetsAt = resetsAt,
                    Status = pct is >= 95 ? ProviderStatus.Critical
                        : pct is >= 80 ? ProviderStatus.Warning
                        : ProviderStatus.Ok
                };
            }

            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                UsageSummary = "Connected (no request quota found)",
                Source = source,
                Status = ProviderStatus.Ok
            };
        }
        catch (Exception ex)
        {
            return new ProviderUsage
            {
                Id = Id,
                DisplayName = DisplayName,
                UsageSummary = "Error reading Cursor usage",
                Source = source,
                Status = ProviderStatus.Error,
                ErrorMessage = ex.Message
            };
        }
    }

    private static string? TryReadCursorDbValue(string key)
    {
        string dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Cursor\User\globalStorage\state.vscdb");

        if (!File.Exists(dbPath)) return null;

        try
        {
            using var conn = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM ItemTable WHERE key = $key LIMIT 1;";
            cmd.Parameters.AddWithValue("$key", key);
            return cmd.ExecuteScalar()?.ToString();
        }
        catch
        {
            return null;
        }
    }
}
