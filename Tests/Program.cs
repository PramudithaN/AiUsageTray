using System.Net;
using System.Text;
using AiUsageTray.Models;
using AiUsageTray.Services.Providers;

if (args.Contains("--live"))
{
    using var api = new HttpClient();
    using var local = new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
            request.RequestUri?.IsLoopback == true || errors == System.Net.Security.SslPolicyErrors.None
    }) { Timeout = TimeSpan.FromMilliseconds(700) };
    var actual = await new GeminiUsageProvider(api, local).FetchManyAsync(new AppSettings(), CancellationToken.None);
    foreach (var row in actual)
        Console.WriteLine($"{row.Id}: {row.Source}, {row.Status}");
    if (!actual.Any(row => row.Source == "Antigravity live"))
        throw new InvalidOperationException("No live Antigravity quota was returned.");
    return;
}

var directory = Path.Combine(Path.GetTempPath(), $"AiUsageTray-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    await File.WriteAllTextAsync(Path.Combine(directory, "hub_test.json"),
        """{"csrfToken":"test-token","httpPort":12345}""");
    var handler = new FakeHandler();
    using var client = new HttpClient(handler);
    var provider = new GeminiUsageProvider(client, client, directory);
    var settings = new AppSettings();

    handler.Summary = """
        {"response":{"groups":[
          {"displayName":"Gemini Models","buckets":[
            {"window":"weekly","remainingFraction":0.5},
            {"window":"5h","remaining":{"remainingFraction":0.2,"resetTime":"2030-01-01T12:00:00Z"}},
            {"window":"bad","remainingFraction":-1}]},
          {"displayName":"Claude and GPT models","buckets":[
            {"window":"5h","remainingFraction":0,"resetTime":"2030-01-02T12:00:00Z"}]}
        ]}}
        """;
    var rows = await provider.FetchManyAsync(settings, CancellationToken.None);
    Check(rows.Count == 2, "Two quota rows");
    Check(rows[0].Id == "gemini" && rows[0].DisplayName == "Gemini Models" &&
        Math.Abs(rows[0].UsedPercentage!.Value - 80) < 0.0001 &&
        rows[0].Status == ProviderStatus.Warning &&
        rows[0].ResetsAt == DateTimeOffset.Parse("2030-01-01T12:00:00Z"), "Gemini maximum and reset");
    Check(rows[1].Id == "antigravity-claude" && rows[1].DisplayName == "Claude & GPT Models" &&
        rows[1].UsedPercentage == 100 &&
        rows[1].Status == ProviderStatus.Critical, "Claude/GPT zero remaining");
    Check(handler.Authenticated && handler.HostIsLoopback, "Loopback and CSRF header");

    handler.Summary = """{"groups":[{"displayName":"Gemini Models","buckets":[{"remainingFraction":0.9}]}]}""";
    handler.Legacy = """
        {"userStatus":{"cascadeModelConfigData":{"clientModelConfigs":[
          {"label":"Claude Sonnet","quotaInfo":{"remainingFraction":0.7}},
          {"label":"GPT-OSS","quotaInfo":{"remainingFraction":0.05,"resetTime":"2030-01-03T00:00:00Z"}},
          {"label":"Gemini Pro","quotaInfo":{"remainingFraction":0.01}},
          {"label":"Claude invalid","quotaInfo":{"remainingFraction":2}}
        ]}}}
        """;
    rows = await provider.FetchManyAsync(settings, CancellationToken.None);
    Check(rows.Count == 2 && Math.Abs(rows[0].UsedPercentage!.Value - 10) < 0.0001,
        "Summary preferred over legacy");
    Check(Math.Abs(rows[1].UsedPercentage!.Value - 95) < 0.0001 &&
        rows[1].Status == ProviderStatus.Critical &&
        rows[1].ResetsAt == DateTimeOffset.Parse("2030-01-03T00:00:00Z"),
        "Most-used legacy model and reset");

    handler.Unavailable = true;
    rows = await provider.FetchManyAsync(settings, CancellationToken.None);
    Check(rows.Count == 1 && rows[0].Source != "Antigravity live" &&
        rows[0].UsageSummary.Contains("Waiting for Antigravity") && rows[0].ErrorMessage is not null,
        "Unavailable service uses the fallback and reports the failure");

    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try
    {
        await provider.FetchManyAsync(settings, cancelled.Token);
        throw new InvalidOperationException("Cancellation was ignored");
    }
    catch (OperationCanceledException) { }

    settings.EnableGemini = false;
    rows = await provider.FetchManyAsync(settings, CancellationToken.None);
    Check(rows.Count == 1 && rows[0].Status == ProviderStatus.NotConfigured, "Disabled provider");
    Console.WriteLine("All Antigravity quota tests passed.");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class FakeHandler : HttpMessageHandler
{
    public string Summary { get; set; } = "{}";
    public string Legacy { get; set; } = "{}";
    public bool Authenticated { get; private set; }
    public bool HostIsLoopback { get; private set; }
    public bool Unavailable { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Authenticated = request.Headers.TryGetValues("X-Codeium-Csrf-Token", out var values) &&
            values.Single() == "test-token";
        HostIsLoopback = request.RequestUri?.IsLoopback == true;
        if (Unavailable) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var body = request.RequestUri!.AbsolutePath.EndsWith("RetrieveUserQuotaSummary", StringComparison.Ordinal)
            ? Summary : Legacy;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });
    }
}
