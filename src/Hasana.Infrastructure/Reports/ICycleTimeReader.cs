using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Reports;

/// <summary>Works out Cycle time from the Activity history and the Due date pauses of completed tasks.</summary>
internal interface ICycleTimeReader
{
    /// <summary>What the tasks of <paramref name="work" /> took in <paramref name="calendar" />, less Milestones, Rejected tasks and subtasks their parent's assignee completed.</summary>
    Task<CountedWork> ReadAsync(CompletedWork work, WorkingCalendar calendar, CancellationToken cancellationToken);
}
