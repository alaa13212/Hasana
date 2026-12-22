using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DependencyConflicts(HasanaDbContext db, IWorkingCalendarService calendars, TimeProvider clock) : IDependencyConflicts
{
    public async Task<IReadOnlyList<long>> InConflictAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> open = tasks.Where(task => task.ClosedAt == null && task.DueDate != null);
        List<LinkedSpans> links = await db.Dependencies.AsNoTracking()
            .Where(link => link.BlockingTask.DueDate != null && open.Any(task => task.Id == link.BlockedTaskId))
            .Select(link => new LinkedSpans(link.BlockedTaskId, link.Type, link.BlockingTask.StartDate, link.BlockingTask.DueDate, link.BlockedTask.StartDate, link.BlockedTask.DueDate))
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return links.Where(link => link.Overlaps(calendar)).Select(link => link.BlockedTaskId).Distinct().ToList();
    }

    public async Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        IReadOnlyList<long> inConflict = await InConflictAsync(db.Tasks.Where(task => taskIds.Contains(task.Id) && task.AssigneeId != null), cancellationToken);
        return inConflict.Count == 0 ? [] : await db.Tasks.AsNoTracking().Where(task => inConflict.Contains(task.Id)).ToListAsync(cancellationToken);
    }

    public async Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken)
    {
        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == link.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == link.BlockedTaskId, cancellationToken);
        return new LinkedSpans(blocked.Id, link.Type, blocking.StartDate, blocking.DueDate, blocked.StartDate, blocked.DueDate).Overlaps(await calendars.ReadCalendarAsync(clock, cancellationToken));
    }

    /// <summary>The dates of the two tasks of a dependency and how it ties them.</summary>
    private sealed record LinkedSpans(long BlockedTaskId, DependencyType Type, DateOnly? BlockingStart, DateOnly? BlockingDue, DateOnly? BlockedStart, DateOnly? BlockedDue)
    {
        public bool Overlaps(WorkingCalendar calendar) =>
            TaskSpan.Of(BlockingStart, BlockingDue) is { } blocking && TaskSpan.Of(BlockedStart, BlockedDue) is { } blocked && new ShiftPull(Type, null, blocking, blocked).IsOverlapping(calendar);
    }
}
