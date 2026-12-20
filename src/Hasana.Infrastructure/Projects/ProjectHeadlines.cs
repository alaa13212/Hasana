using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectHeadlines(HasanaDbContext db, IWorkingCalendarService calendar, TimeProvider clock) : IProjectHeadlines
{
    public async Task<IReadOnlyList<HeadlinedProject>> ReadAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        int windowDays = await db.ReadBacklogWindowDaysAsync(cancellationToken);
        DateTimeOffset since = now.DaysBefore(windowDays);
        HeadlineMoment moment = new(now, (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today, windowDays);
        IQueryable<TaskItem> topLevel = db.Tasks.Where(task => task.ParentId == null);
        List<Counted> counted = await projects.AsNoTracking().Include(project => project.Team)
            .Select(project => new Counted(project, new ProjectTally(
                topLevel.Count(task => db.TaskHomes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)),
                topLevel.Count(task => task.ClosedAt != null && db.TaskHomes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)),
                topLevel.Count(task => task.ClosedAt >= since && db.TaskHomes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)),
                topLevel.Where(task => task.ClosedAt == null && db.TaskHomes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)).Min(task => (DateTimeOffset?)task.CreatedAt),
                db.StatusUpdates.Where(update => update.ProjectId == project.Id).OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
                    .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault())))
            .ToListAsync(cancellationToken);
        return counted.Select(row => new HeadlinedProject(row.Project, ProjectHeadline.From(row.Project, new ProjectHeadlineReadout(row.Tally, moment)))).ToList();
    }

    private sealed record Counted(Project Project, ProjectTally Tally);
}
