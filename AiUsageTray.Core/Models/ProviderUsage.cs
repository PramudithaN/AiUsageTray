namespace AiUsageTray.Models;

public enum ProviderStatus
{
    Ok,
    Warning,
    Critical,
    NotConfigured,
    Error
}

public sealed record QuotaBucket(string Label, double UsedPercentage, DateTimeOffset? ResetsAt = null)
{
    public string ResetDisplay
    {
        get
        {
            if (ResetsAt is null) return string.Empty;
            var diff = ResetsAt.Value - DateTimeOffset.Now;
            if (diff <= TimeSpan.Zero) return "resets soon";
            if (diff.TotalHours < 1) return $"resets in {Math.Max(1, (int)diff.TotalMinutes)}m";
            if (diff.TotalDays < 1) return $"resets in {(int)diff.TotalHours}h {diff.Minutes}m";
            return $"resets {ResetsAt.Value.LocalDateTime:MMM d}";
        }
    }
}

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
                string reset = string.IsNullOrWhiteSpace(b.ResetDisplay) ? string.Empty : $" ({b.ResetDisplay})";
                return ShowRemaining ? $"{b.Label}: {val:0}% left{reset}" : $"{b.Label}: {val:0}%{reset}";
            }));
        }
    }

    /// <summary>
    /// Secondary detail, e.g. source ("Local CLI", "Browser Cookie", "GitHub API").
    /// </summary>
    public string Source { get; init; } = string.Empty;
    public string DetailTooltip
    {
        get
        {
            var lines = new List<string>();
            if (Buckets.Count > 0)
            {
                foreach (var b in Buckets)
                {
                    double val = ShowRemaining
                        ? Math.Clamp(100.0 - b.UsedPercentage, 0, 100)
                        : Math.Clamp(b.UsedPercentage, 0, 100);
                    string label = char.ToUpper(b.Label[0]) + b.Label[1..];
                    string pct = b.UsedPercentage >= 99.5
                        ? (ShowRemaining ? "0% left (limit reached)" : "100% used (limit reached)")
                        : (ShowRemaining ? $"{val:0}% left" : $"{val:0}% used");
                    string reset = string.IsNullOrWhiteSpace(b.ResetDisplay)
                        ? string.Empty
                        : $" · {char.ToUpper(b.ResetDisplay[0]) + b.ResetDisplay[1..]}";
                    lines.Add($"{label}: {pct}{reset}");
                }
            }
            else if (!string.IsNullOrWhiteSpace(UsageSummary))
            {
                string reset = string.IsNullOrWhiteSpace(ResetDisplay) ? string.Empty : $" · {ResetDisplay}";
                lines.Add($"{UsageSummary}{reset}");
            }

            var meta = string.Join(" · ", new[]
            {
                string.IsNullOrWhiteSpace(Source) ? null : Source,
                $"Checked {UpdatedAt.LocalDateTime:HH:mm}"
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrWhiteSpace(meta)) lines.Add(meta);
            if (!string.IsNullOrWhiteSpace(ErrorMessage)) lines.Add(ErrorMessage);
            if (!string.IsNullOrWhiteSpace(SetupHint)) lines.Add(SetupHint);

            return string.Join(Environment.NewLine, lines);
        }
    }
    public string? SetupHint { get; init; }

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

    private QuotaBucket? FindBucket(string keyword) =>
        Buckets.FirstOrDefault(b => b.Label.Contains(keyword, StringComparison.OrdinalIgnoreCase));

    public QuotaBucket? PrimaryBucket => FindBucket("5h");

    public QuotaBucket? SecondaryBucket =>
        PrimaryBucket is not null
            ? Buckets.FirstOrDefault(b => !ReferenceEquals(b, PrimaryBucket))
            : null;

    public bool HasSecondaryBucket => SecondaryBucket is not null;

    public bool IsExhausted =>
        (UsedPercentage.HasValue && UsedPercentage.Value >= 99.5) ||
        Buckets.Any(b => b.UsedPercentage >= 99.5);

    public bool IsSecondaryExhausted =>
        SecondaryBucket is not null && SecondaryBucket.UsedPercentage >= 99.5;

    private static ProviderStatus BucketStatus(double usedPct) =>
        usedPct >= 95 ? ProviderStatus.Critical
        : usedPct >= 80 ? ProviderStatus.Warning
        : ProviderStatus.Ok;

    /// <summary>
    /// Status strictly for the primary bar (5h window when present) so weekly warnings
    /// do not falsely color a healthy 5h bar orange.
    /// </summary>
    public ProviderStatus PrimaryBarStatus =>
        PrimaryBucket is not null
            ? BucketStatus(PrimaryBucket.UsedPercentage)
            : Status;

    /// <summary>
    /// Status strictly for the secondary (weekly) inline dot indicator.
    /// </summary>
    public ProviderStatus SecondaryStatus =>
        SecondaryBucket is not null
            ? BucketStatus(SecondaryBucket.UsedPercentage)
            : ProviderStatus.Ok;

    public double PrimaryBarValue =>
        IsExhausted
            ? 0
            : PrimaryBucket is not null
                ? (ShowRemaining ? Math.Clamp(100.0 - PrimaryBucket.UsedPercentage, 0, 100) : Math.Clamp(PrimaryBucket.UsedPercentage, 0, 100))
                : BarValue;

    public string PrimaryPercentageDisplay
    {
        get
        {
            if (IsExhausted) return "Limit reached";
            double? val = PrimaryBucket is not null
                ? (ShowRemaining ? Math.Clamp(100.0 - PrimaryBucket.UsedPercentage, 0, 100) : Math.Clamp(PrimaryBucket.UsedPercentage, 0, 100))
                : DisplayPercentage;
            if (!val.HasValue) return "--";
            return ShowRemaining ? $"{val.Value:0}% left" : $"{val.Value:0}% used";
        }
    }

    public string PrimaryMetaLeftDisplay
    {
        get
        {
            if (IsSecondaryExhausted && SecondaryBucket is not null)
            {
                string reset = string.IsNullOrWhiteSpace(SecondaryBucket.ResetDisplay)
                    ? "Limit reached"
                    : $"Weekly {SecondaryBucket.ResetDisplay}";
                return reset;
            }

            if (PrimaryBucket is not null)
            {
                return string.IsNullOrWhiteSpace(PrimaryBucket.ResetDisplay)
                    ? "5h ready"
                    : char.ToUpper(PrimaryBucket.ResetDisplay[0]) + PrimaryBucket.ResetDisplay[1..];
            }

            if (Buckets.Count == 0 && !string.IsNullOrWhiteSpace(UsageSummary) && UsageSummary != "Not configured")
            {
                return string.IsNullOrWhiteSpace(ResetDisplay)
                    ? UsageSummary
                    : $"{UsageSummary} · {ResetDisplay}";
            }

            return string.IsNullOrWhiteSpace(ResetDisplay) ? UsageSummary : ResetDisplay;
        }
    }

    public string SecondaryInlineDisplay
    {
        get
        {
            if (SecondaryBucket is null) return string.Empty;
            string label = char.ToUpper(SecondaryBucket.Label[0]) + SecondaryBucket.Label[1..];
            double val = ShowRemaining
                ? Math.Clamp(100.0 - SecondaryBucket.UsedPercentage, 0, 100)
                : Math.Clamp(SecondaryBucket.UsedPercentage, 0, 100);
            return ShowRemaining ? $"{label} {val:0}% left" : $"{label} {val:0}%";
        }
    }

    public string PrimarySummaryDisplay => PrimaryMetaLeftDisplay;

    public string PrimaryResetDisplay =>
        PrimaryBucket is not null
            ? (string.IsNullOrWhiteSpace(PrimaryBucket.ResetDisplay) ? "Ready" : char.ToUpper(PrimaryBucket.ResetDisplay[0]) + PrimaryBucket.ResetDisplay[1..])
            : ResetDisplay;

    public double SecondaryBarValue =>
        SecondaryBucket is not null
            ? (ShowRemaining ? Math.Clamp(100.0 - SecondaryBucket.UsedPercentage, 0, 100) : Math.Clamp(SecondaryBucket.UsedPercentage, 0, 100))
            : 0;

    public string SecondaryLabelDisplay => SecondaryInlineDisplay;

    public string SecondaryResetDisplay
    {
        get
        {
            if (SecondaryBucket is null || string.IsNullOrWhiteSpace(SecondaryBucket.ResetDisplay))
                return string.Empty;
            return char.ToUpper(SecondaryBucket.ResetDisplay[0]) + SecondaryBucket.ResetDisplay[1..];
        }
    }
}
