using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Reports;

/// <summary>Works out Cycle time from the Activity history and the Due date pauses of completed tasks.</summary>
internal interface ICycleTimeReader
{
    /// <summary>
    ///     What the tasks of <paramref name="work" /> took in <paramref name="calendar" />. Milestones, Rejected tasks, and subtasks that at completion were
    ///     with their parent's assignee, or with nobody while the parent had an assignee, are neither counted nor among those left out.
    /// </summary>
    Task<CycleTimeReading> ReadAsync(CompletedWork work, WorkingCalendar calendar, CancellationToken cancellationToken);
}
