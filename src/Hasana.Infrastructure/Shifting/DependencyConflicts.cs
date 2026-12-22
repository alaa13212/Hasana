using Hasana.Application.Calendar;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DependencyConflicts(HasanaDbContext db, IWorkingCalendarService calendars, TimeProvider clock) : IDependencyConflicts
{
    public async Task<IReadOnlyList<DependencyLine>> ReadLinesAsync(IQueryable<Dependency> links, CancellationToken cancellationToken)
    {
        List<LinkedSpans> dated = await links.AsNoTracking().Where(link => link.BlockingTask.DueDate != null && link.BlockedTask.DueDate != null)
            .OrderBy(link => link.BlockingTaskId).ThenBy(link => link.BlockedTaskId)
            .Select(link => new LinkedSpans(link, link.BlockingTask.StartDate, link.BlockingTask.DueDate, link.BlockedTask.StartDate, link.BlockedTask.DueDate,
                link.BlockingTask.ClosedAt == null && link.BlockedTask.ClosedAt == null))
            .ToListAsync(cancellationToken);
        if (dated.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return dated.Select(spans => DependencyLine.From(spans.Link, spans.IsInConflict(calendar))).ToList();
    }

    public async Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        IReadOnlyList<DependencyLine> onAssigned = await ReadLinesAsync(db.Dependencies.Where(link => taskIds.Contains(link.BlockedTaskId) && link.BlockedTask.AssigneeId != null), cancellationToken);
        long[] inConflict = onAssigned.Where(line => line.IsInConflict).Select(line => line.BlockedTaskId).Distinct().ToArray();
        return inConflict.Length == 0 ? [] : await db.Tasks.AsNoTracking().Where(task => inConflict.Contains(task.Id)).ToListAsync(cancellationToken);
    }

    public async Task<bool> IsInConflictAsync(Dependency link, CancellationToken cancellationToken)
    {
        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == link.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == link.BlockedTaskId, cancellationToken);
        return new LinkedSpans(link, blocking.StartDate, blocking.DueDate, blocked.StartDate, blocked.DueDate, !blocking.IsClosed && !blocked.IsClosed).IsInConflict(await calendars.ReadCalendarAsync(clock, cancellationToken));
    }

    /// <summary>A dependency with the dates of its two tasks and whether both tasks are open.</summary>
    private sealed record LinkedSpans(Dependency Link, DateOnly? BlockingStart, DateOnly? BlockingDue, DateOnly? BlockedStart, DateOnly? BlockedDue, bool IsOpen)
    {
        /// <summary>Whether both tasks are open and the blocked one overlaps the blocking one, as the type ties them.</summary>
        public bool IsInConflict(WorkingCalendar calendar) =>
            IsOpen && TaskSpan.Of(BlockingStart, BlockingDue) is { } blocking && TaskSpan.Of(BlockedStart, BlockedDue) is { } blocked && new ShiftPull(Link.Type, null, blocking, blocked).IsOverlapping(calendar);
    }
}
