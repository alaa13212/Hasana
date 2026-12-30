using Hasana.Domain.DailyChecks;

namespace Hasana.Application.DailyChecks;

/// <summary>A Daily check, and whether the last try to post its report failed.</summary>
public sealed record DailyCheckView(long Id, string ChannelName, DailyCheckValues Values, bool DidLastRunFail)
{
    public static DailyCheckView From(DailyCheck check) => new(check.Id, check.ChannelName, check.Values, check.DidLastRunFail);
}
