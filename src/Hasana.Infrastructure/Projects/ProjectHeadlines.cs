using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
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
        List<HeadlinedProject> headlined = new(listed.Count);
        foreach (Project project in listed)
        {
            BacklogHealth? backlog = project.Kind == ProjectKind.Backlog ? await health.ReadAsync(project.Id, cancellationToken) : null;
            ProjectHeadlineReadout readout = new(await CountAsync(project.Id, cancellationToken), today, backlog);
            headlined.Add(new HeadlinedProject(project, ProjectHeadline.From(project, readout)));
        }

        return headlined;
    }

    private async Task<ProjectTally> CountAsync(long projectId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> counted = db.TopLevelTasksOf(projectId).AsNoTracking();
        StatusUpdateValue? status = await db.StatusUpdates.AsNoTracking().Where(update => update.ProjectId == projectId)
            .OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
            .Select(update => (StatusUpdateValue?)update.Value).FirstOrDefaultAsync(cancellationToken);
        return new ProjectTally(await counted.CountAsync(cancellationToken), await counted.CountAsync(task => task.ClosedAt != null, cancellationToken), status);
    }
}
