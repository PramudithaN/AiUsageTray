namespace AiUsageTray.Models;

public enum ProviderStatus
{
    Ok,
    Warning,
    Critical,
    NotConfigured,
    Error
}

public sealed record QuotaBucket(string Label, double UsedPercentage);

public sealed class ProviderUsage
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public string PlanName { get; init; } = string.Empty;

    /// <summary>
    /// Usage percentage from 0 to 100. Null if unavailable/unconfigured.
    /// </summary>
    public double? UsedPercentage { get; init; }

    /// <summary>
    /// Optional breakdown buckets (e.g. 5h, weekly) so summary updates dynamically for used vs remaining.
    /// </summary>
    public IReadOnlyList<QuotaBucket> Buckets { get; init; } = [];

    /// <summary>
    /// Primary metric label, e.g. "420 / 500 requests" or "1.4M / 2M tokens".
    /// </summary>
    public string UsageSummary { get; init; } = "Not configured";

    public string SummaryDisplay
    {
        get
        {
            if (Buckets.Count == 0) return UsageSummary;
            return string.Join(" · ", Buckets.Select(b =>
            {
                double val = ShowRemaining
                    ? Math.Clamp(100.0 - b.UsedPercentage, 0, 100)
                    : Math.Clamp(b.UsedPercentage, 0, 100);
                return ShowRemaining ? $"{b.Label}: {val:0}% left" : $"{b.Label}: {val:0}%";
            }));
        }
    }

    /// <summary>
    /// Secondary detail, e.g. source ("Local CLI", "Browser Cookie", "GitHub API").
    /// </summary>
    public string Source { get; init; } = string.Empty;

    public DateTimeOffset? ResetsAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.Now;
    public ProviderStatus Status { get; init; } = ProviderStatus.NotConfigured;
    public string? ErrorMessage { get; init; }
    public bool ShowRemaining { get; set; }

    public double? DisplayPercentage =>
        UsedPercentage.HasValue
            ? (ShowRemaining ? Math.Clamp(100.0 - UsedPercentage.Value, 0, 100) : Math.Clamp(UsedPercentage.Value, 0, 100))
            : null;

    public string ResetDisplay
    {
        get
        {
            if (ResetsAt is null) return string.Empty;
            var diff = ResetsAt.Value - DateTimeOffset.Now;
            if (diff <= TimeSpan.Zero) return "Resets soon";
            if (diff.TotalHours < 1) return $"Resets in {Math.Max(1, (int)diff.TotalMinutes)}m";
            if (diff.TotalDays < 1) return $"Resets in {(int)diff.TotalHours}h {diff.Minutes}m";
            return $"Resets {ResetsAt.Value.LocalDateTime:MMM d}";
        }
    }

    public string PercentageDisplay =>
        DisplayPercentage.HasValue ? $"{DisplayPercentage.Value:0}%" : "--";

    public double BarValue =>
        DisplayPercentage ?? 0;
}
