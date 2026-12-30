using Hasana.Domain.Localisation;

namespace Hasana.Domain.DailyChecks;

/// <summary>What a workspace admin sets of a Daily check: the time of day its report goes out, in the organisation's time zone, the language of the report, and whom it mentions.</summary>
public sealed record DailyCheckValues(TimeOnly Time, Language Language)
{
    /// <summary>The reasons a new check mentions people for.</summary>
    public const MentionReason FIRST_REASONS = MentionReason.NoDailyUpdate;

    /// <summary>The reasons the report mentions people for.</summary>
    public MentionReason Reasons { get; init; } = FIRST_REASONS;
}
