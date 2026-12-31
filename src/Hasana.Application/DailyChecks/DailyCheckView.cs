using Hasana.Domain.DailyChecks;

namespace Hasana.Application.DailyChecks;

/// <summary>A Daily check, and whether the last try to post its report failed.</summary>
public sealed record DailyCheckView(long Id, string ChannelName, DailyCheckValues Values, bool DidLastRunFail)
{
    /// <summary>Why the check cannot run; null while nothing is known to keep it from running.</summary>
    public DailyCheckProblem? Problem { get; init; }

    /// <summary>Whether a look at the channel without posting always shows that <see cref="Problem" /> is over; for the others the next report may be the first to show it.</summary>
    public bool CanLookShowRepair => Problem is not (DailyCheckProblem.PostingRestricted or DailyCheckProblem.Refused);

    /// <summary><paramref name="check" /> as it is <paramref name="today" />, without the Skip dates that have passed.</summary>
    public static DailyCheckView From(DailyCheck check, DateOnly today) => new(check.Id, check.ChannelName, check.Values.From(today), check.DidLastRunFail) { Problem = check.Problem };
}
