using Hasana.Domain.Calendar;

namespace Hasana.Domain.GitHub;

/// <summary>A snapshot to take over, with whether app accounts' reviews count and the calendar of the moment.</summary>
public sealed record PullRequestReading(PullRequestSnapshot Snapshot, bool ShouldCountBots, WorkingCalendar Calendar);
