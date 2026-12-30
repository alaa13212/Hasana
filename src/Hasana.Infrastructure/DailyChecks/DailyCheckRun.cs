using Hasana.Domain.DailyChecks;
using Hasana.Domain.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>The making of one report by one process: the check as it was taken, the connection it goes through and the day it is for.</summary>
internal sealed record DailyCheckRun(DailyCheck Check, SlackConnection Connection, DateOnly Day)
{
    /// <summary>When the day began in the organisation's time zone.</summary>
    public required DateTimeOffset DayStart { get; init; }

    /// <summary>Until when the process keeps the check from others, which no other process has the same of.</summary>
    public required DateTimeOffset TakenUntil { get; set; }
}
