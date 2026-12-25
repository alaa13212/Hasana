using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Reports;

/// <summary>The time from <paramref name="From" /> until just before <paramref name="Until" />, whose tasks and reviews are read in <paramref name="Calendar" />.</summary>
internal readonly record struct ReportSpan(DateTimeOffset From, DateTimeOffset Until, WorkingCalendar Calendar)
{
    /// <summary>Whether the part of each team in the tasks is read too.</summary>
    public bool IsByTeam { get; init; }
}
