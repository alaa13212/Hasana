using Hasana.Domain.DailyChecks;

namespace Hasana.Application.DailyChecks;

/// <summary>A Daily check, and whether the last try to post its report failed.</summary>
public sealed record DailyCheckView(long Id, string ChannelName, DailyCheckValues Values, bool DidLastRunFail)
{
    /// <summary>Why the check cannot run; null while nothing is known to keep it from running.</summary>
    public DailyCheckProblem? Problem { get; init; }

    public static DailyCheckView From(DailyCheck check) => new(check.Id, check.ChannelName, check.Values, check.DidLastRunFail) { Problem = check.Problem };
}
