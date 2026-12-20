using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class MilestoneReader(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendars, TimeProvider clock) : IMilestoneReader
{
    private static readonly WorkStatus[] REACHED = [WorkStatus.Done, WorkStatus.Approved];

    public async Task<IReadOnlyDictionary<long, MilestoneProgress>> ReadProgressAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken)
    {
        long[] ids = projectIds.Distinct().ToArray();
        IQueryable<TaskItem> owned = db.Tasks.AsNoTracking().Where(task => task.IsMilestone && ids.Contains(task.ProjectId));
        var counts = await owned.GroupBy(task => task.ProjectId)
            .Select(group => new { ProjectId = group.Key, Count = group.Count(), Reached = group.Count(task => REACHED.Contains(task.Status)) })
            .ToListAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> next = await owned.Where(scope.Tasks).Where(task => task.ClosedAt == null)
            .GroupBy(task => task.ProjectId)
            .Select(group => group.OrderBy(task => task.DueDate == null).ThenBy(task => task.DueDate).ThenBy(task => task.Id).First())
            .ToListAsync(cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        return ids.ToDictionary(id => id, id => counts.SingleOrDefault(count => count.ProjectId == id) is { } count
            ? new MilestoneProgress(count.Count, count.Reached, next.SingleOrDefault(task => task.ProjectId == id) is { } first ? MilestoneView.From(first, today) : null)
            : MilestoneProgress.None);
    }

    public async Task<ProjectMilestones> ReadAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.AsNoTracking().Where(task => task.IsMilestone && task.ProjectId == projectId).Where(scope.Tasks);
        TaskItem? lastReached = await readable.Where(task => REACHED.Contains(task.Status))
            .OrderByDescending(task => task.DueDate != null).ThenByDescending(task => task.DueDate).ThenByDescending(task => task.ClosedAt)
            .FirstOrDefaultAsync(cancellationToken);
        List<TaskItem> open = await readable.Where(task => task.ClosedAt == null)
            .OrderBy(task => task.DueDate == null).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Take(ProjectMilestones.MAX_LISTED - (lastReached is null ? 0 : 1))
            .ToListAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IEnumerable<TaskItem> listed = lastReached is null ? open : open.Prepend(lastReached);
        MilestoneProgress progress = (await ReadProgressAsync([projectId], cancellationToken))[projectId];
        return new ProjectMilestones(progress, listed.Select(task => MilestoneView.From(task, calendar.Today)).ToList());
    }
}
