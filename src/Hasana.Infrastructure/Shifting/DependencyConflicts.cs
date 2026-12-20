using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DependencyConflicts(HasanaDbContext db, IWorkingCalendarService calendars, TimeProvider clock) : IDependencyConflicts
{
    public async Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        List<TaskItem> open = await db.Tasks.AsNoTracking().Where(task => taskIds.Contains(task.Id) && task.ClosedAt == null && task.AssigneeId != null).ToListAsync(cancellationToken);
        if (open.Count == 0)
            return [];

        long[] openIds = open.Select(task => task.Id).ToArray();
        ILookup<long, BlockingSpan> blocking = (await db.Dependencies.AsNoTracking().Where(link => openIds.Contains(link.BlockedTaskId))
            .Select(link => new BlockingSpan(link.BlockedTaskId, link.Type, link.BlockingTask.StartDate, link.BlockingTask.DueDate)).ToListAsync(cancellationToken)).ToLookup(link => link.BlockedTaskId);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return open.Where(task => TaskSpan.Of(task) is { } span && blocking[task.Id].Any(link => link.Overlaps(span, calendar))).ToList();
    }

    public async Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken)
    {
        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == link.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == link.BlockedTaskId, cancellationToken);
        return TaskSpan.Of(blocked) is { } span
               && new BlockingSpan(blocked.Id, link.Type, blocking.StartDate, blocking.DueDate).Overlaps(span, await calendars.ReadCalendarAsync(clock, cancellationToken));
    }

    /// <summary>The span of a task the blocked task with <paramref name="BlockedTaskId" /> waits on, and how the link between them ties it.</summary>
    private sealed record BlockingSpan(long BlockedTaskId, DependencyType Type, DateOnly? Start, DateOnly? Due)
    {
        public bool Overlaps(TaskSpan blocked, WorkingCalendar calendar) =>
            TaskSpan.Of(Start, Due) is { } span && new ShiftPull(Type, null, span, blocked).OverlapDays(calendar) > 0;
    }
}
