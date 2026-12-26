using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectHeadlines(HasanaDbContext db, IWorkingCalendarService calendar, IBacklogHealthReader health, TimeProvider clock) : IProjectHeadlines
{
    public async Task<IReadOnlyList<HeadlinedProject>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        DateOnly today = (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
        List<Project> listed = await projects.AsNoTracking().Include(project => project.Team).ToListAsync(cancellationToken);
        long[] projectIds = listed.Select(project => project.Id).ToArray();
        IReadOnlyDictionary<long, BacklogHealth> backlogs =
            await health.ReadAsync(listed.Where(project => project.Kind == ProjectKind.Backlog).Select(project => project.Id).ToList(), cancellationToken);
        Dictionary<long, ProjectTally> tallies = await CountAsync(projectIds, cancellationToken);
        return listed.Select(project => new HeadlinedProject(project,
            ProjectHeadline.From(project, new ProjectHeadlineReadout(tallies.GetValueOrDefault(project.Id), today, backlogs.GetValueOrDefault(project.Id))))).ToList();
    }

    /// <summary>The tally of each of the projects with <paramref name="projectIds" />, by its id.</summary>
    private async Task<Dictionary<long, ProjectTally>> CountAsync(long[] projectIds, CancellationToken cancellationToken)
    {
        Dictionary<long, StatusUpdateValue> statuses = await db.LatestStatusesAsync(projectIds, cancellationToken);
        var counts = await db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId))
            .Join(db.Tasks.Where(task => task.ParentId == null), home => home.TaskId, task => task.Id, (home, task) => new { home.ProjectId, IsCompleted = task.ClosedAt != null })
            .GroupBy(task => task.ProjectId)
            .Select(tasks => new { ProjectId = tasks.Key, Count = tasks.Count(), CompletedCount = tasks.Count(task => task.IsCompleted) })
            .ToDictionaryAsync(tasks => tasks.ProjectId, cancellationToken);
        return projectIds.ToDictionary(id => id, id => new ProjectTally(counts.GetValueOrDefault(id)?.Count ?? 0, counts.GetValueOrDefault(id)?.CompletedCount ?? 0, statuses.StatusOf(id)));
    }
}
