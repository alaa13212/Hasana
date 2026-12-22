using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DependencyConflicts(HasanaDbContext db, IWorkingCalendarService calendars, TimeProvider clock) : IDependencyConflicts
{
    public async Task<IReadOnlyList<long>> InConflictAsync(IQueryable<TaskItem> tasks, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        IQueryable<Dependency> between = db.Dependencies.Where(link => link.BlockingTask.ClosedAt == null && readable.Any(task => task.Id == link.BlockingTaskId)
                                                                       && link.BlockedTask.ClosedAt == null && tasks.Any(task => task.Id == link.BlockedTaskId));
        return (await OverlappingAsync(between, cancellationToken)).Select(link => link.BlockedTaskId).Distinct().ToList();
    }

    public async Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        IQueryable<Dependency> onAssigned = db.Dependencies.Where(link => taskIds.Contains(link.BlockedTaskId) && link.BlockedTask.ClosedAt == null && link.BlockedTask.AssigneeId != null);
        long[] inConflict = (await OverlappingAsync(onAssigned, cancellationToken)).Select(link => link.BlockedTaskId).Distinct().ToArray();
        return inConflict.Length == 0 ? [] : await db.Tasks.AsNoTracking().Where(task => inConflict.Contains(task.Id)).ToListAsync(cancellationToken);
    }

    public async Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken)
    {
        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == link.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == link.BlockedTaskId, cancellationToken);
        return new LinkedSpans(link, blocking.StartDate, blocking.DueDate, blocked.StartDate, blocked.DueDate).Overlaps(await calendars.ReadCalendarAsync(clock, cancellationToken));
    }

    /// <summary>Those of <paramref name="links" /> whose blocked task overlaps the blocking task now, as the link's type ties them.</summary>
    private async Task<IReadOnlyList<Dependency>> OverlappingAsync(IQueryable<Dependency> links, CancellationToken cancellationToken)
    {
        List<LinkedSpans> dated = await links.AsNoTracking().Where(link => link.BlockingTask.DueDate != null && link.BlockedTask.DueDate != null)
            .Select(link => new LinkedSpans(link, link.BlockingTask.StartDate, link.BlockingTask.DueDate, link.BlockedTask.StartDate, link.BlockedTask.DueDate))
            .ToListAsync(cancellationToken);
        if (dated.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return dated.Where(spans => spans.Overlaps(calendar)).Select(spans => spans.Link).ToList();
    }

    /// <summary>A dependency with the dates of its two tasks.</summary>
    private sealed record LinkedSpans(Dependency Link, DateOnly? BlockingStart, DateOnly? BlockingDue, DateOnly? BlockedStart, DateOnly? BlockedDue)
    {
        public bool Overlaps(WorkingCalendar calendar) =>
            TaskSpan.Of(BlockingStart, BlockingDue) is { } blocking && TaskSpan.Of(BlockedStart, BlockedDue) is { } blocked && new ShiftPull(Link.Type, null, blocking, blocked).IsOverlapping(calendar);
    }
}
