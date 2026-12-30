using Hasana.Domain.DailyChecks;

namespace Hasana.Application.DailyChecks;

/// <summary>A Daily check, and whether the last try to post its report failed.</summary>
public sealed record DailyCheckView(long Id, string ChannelName, DailyCheckValues Values, bool DidLastRunFail)
{
    /// <summary><paramref name="check" /> as it is <paramref name="today" />, without the Skip dates that have passed.</summary>
    public static DailyCheckView From(DailyCheck check, DateOnly today) => new(check.Id, check.ChannelName, check.Values.From(today), check.DidLastRunFail);
}
