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
        List<LinkedSpans> dated = await ReadDatedAsync(links, cancellationToken);
        if (dated.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return dated.OrderBy(spans => spans.Link.BlockingTaskId).ThenBy(spans => spans.Link.BlockedTaskId)
            .Select(spans => DependencyLine.From(spans.Link, spans.IsOpen && spans.Overlaps(calendar))).ToList();
    }

    public async Task<IReadOnlyList<TaskItem>> AssignedInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return [];

        IQueryable<Dependency> onAssigned = db.Dependencies.Where(link => taskIds.Contains(link.BlockedTaskId) && link.BlockedTask.ClosedAt == null && link.BlockedTask.AssigneeId != null);
        List<LinkedSpans> dated = await ReadDatedAsync(onAssigned, cancellationToken);
        if (dated.Count == 0)
            return [];

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        long[] inConflict = dated.Where(spans => spans.Overlaps(calendar)).Select(spans => spans.Link.BlockedTaskId).Distinct().ToArray();
        return inConflict.Length == 0 ? [] : await db.Tasks.AsNoTracking().Where(task => inConflict.Contains(task.Id)).ToListAsync(cancellationToken);
    }

    public async Task<bool> OverlapsAsync(Dependency link, CancellationToken cancellationToken)
    {
        TaskItem blocking = await db.Tasks.SingleAsync(task => task.Id == link.BlockingTaskId, cancellationToken);
        TaskItem blocked = await db.Tasks.SingleAsync(task => task.Id == link.BlockedTaskId, cancellationToken);
        return new LinkedSpans(link, blocking.StartDate, blocking.DueDate, blocked.StartDate, blocked.DueDate, !blocking.IsClosed && !blocked.IsClosed).Overlaps(await calendars.ReadCalendarAsync(clock, cancellationToken));
    }

    /// <summary>Those of <paramref name="links" /> whose two tasks have dates, with those dates.</summary>
    private static Task<List<LinkedSpans>> ReadDatedAsync(IQueryable<Dependency> links, CancellationToken cancellationToken) =>
        links.AsNoTracking().Where(link => link.BlockingTask.DueDate != null && link.BlockedTask.DueDate != null)
            .Select(link => new LinkedSpans(link, link.BlockingTask.StartDate, link.BlockingTask.DueDate, link.BlockedTask.StartDate, link.BlockedTask.DueDate,
                link.BlockingTask.ClosedAt == null && link.BlockedTask.ClosedAt == null))
            .ToListAsync(cancellationToken);

    /// <summary>A dependency with the dates of its two tasks and whether both tasks are open.</summary>
    private sealed record LinkedSpans(Dependency Link, DateOnly? BlockingStart, DateOnly? BlockingDue, DateOnly? BlockedStart, DateOnly? BlockedDue, bool IsOpen)
    {
        public bool Overlaps(WorkingCalendar calendar) =>
            TaskSpan.Of(BlockingStart, BlockingDue) is { } blocking && TaskSpan.Of(BlockedStart, BlockedDue) is { } blocked && new ShiftPull(Link.Type, null, blocking, blocked).IsOverlapping(calendar);
    }
}
