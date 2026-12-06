using AiUsageTray.Models;

namespace AiUsageTray.Services.Providers;

public interface IUsageProvider
{
    string Id { get; }
    string DisplayName { get; }
    Task<ProviderUsage> FetchAsync(AppSettings settings, CancellationToken ct);

    async Task<IReadOnlyList<ProviderUsage>> FetchManyAsync(AppSettings settings, CancellationToken ct) =>
        [await FetchAsync(settings, ct)];
}
