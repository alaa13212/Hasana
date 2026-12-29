using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectHeadlines(HasanaDbContext db, IWorkingCalendarService calendar, IBacklogHealthReader health, IStatusOwings owings, TimeProvider clock) : IProjectHeadlines
{
    public async Task<IReadOnlyList<HeadlinedProject>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        WorkingCalendar days = await calendar.ReadCalendarAsync(clock, cancellationToken);
        List<Project> listed = await projects.AsNoTracking().Include(project => project.Team).ToListAsync(cancellationToken);
        long[] projectIds = listed.Select(project => project.Id).ToArray();
        IReadOnlyDictionary<long, BacklogHealth> backlogs =
            await health.ReadAsync(listed.Where(project => project.Kind == ProjectKind.Backlog).Select(project => project.Id).ToList(), cancellationToken);
        IReadOnlyDictionary<long, ProjectTally> tallies = await ReadTalliesAsync(projectIds, cancellationToken);
        IReadOnlyDictionary<long, ProjectStatusReadout> statuses = await owings.ReadStatusesAsync(projectIds, days, cancellationToken);
        return listed.Select(project => new HeadlinedProject(project,
            ProjectHeadline.From(project, new ProjectHeadlineReadout(tallies.GetValueOrDefault(project.Id), statuses.GetValueOrDefault(project.Id), days.Today, backlogs.GetValueOrDefault(project.Id))))).ToList();
    }

    public async Task<IReadOnlyDictionary<long, ProjectTally>> ReadTalliesAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken)
    {
        var counts = await db.TaskHomes.Where(home => projectIds.Contains(home.ProjectId))
            .Join(db.Tasks.Where(task => task.ParentId == null), home => home.TaskId, task => task.Id, (home, task) => new { home.ProjectId, IsCompleted = task.ClosedAt != null })
            .GroupBy(task => task.ProjectId)
            .Select(tasks => new { ProjectId = tasks.Key, Count = tasks.Count(), CompletedCount = tasks.Count(task => task.IsCompleted) })
            .ToDictionaryAsync(tasks => tasks.ProjectId, cancellationToken);
        return projectIds.ToDictionary(id => id, id => new ProjectTally(counts.GetValueOrDefault(id)?.Count ?? 0, counts.GetValueOrDefault(id)?.CompletedCount ?? 0));
    }
}
