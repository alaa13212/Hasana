using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Domain.Organisations;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectListHomesReader(HasanaDbContext db, IWorkingCalendarService calendar, ITaskFiltering filtering, TimeProvider clock) : IProjectListHomes
{
    public async Task<ProjectListHomes> ReadAsync(ProjectListRequest request, CancellationToken cancellationToken)
    {
        (Project project, ProjectQuery query, ReadScope scope) = request;
        TaskFilter filter = query.Filter ?? project.DefaultFilter;
        bool isWindowed = filter is TaskFilter.OpenAndRecentlyClosed or TaskFilter.CompletedOnly;
        int windowDays = query.WindowDays ?? (isWindowed ? await ReadBacklogWindowDaysAsync(cancellationToken) : Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS);
        DateTimeOffset since = query.Since is { } day ? (await calendar.ReadCalendarAsync(clock, cancellationToken)).StartOf(day) : clock.GetUtcNow().DaysBefore(windowDays);
        IQueryable<TaskHome> homes = db.TaskHomes.AsNoTracking().Where(home => home.ProjectId == project.Id);
        homes = filter switch
        {
            TaskFilter.Incomplete => homes.Where(home => home.Task.ClosedAt == null),
            TaskFilter.OpenAndRecentlyClosed => homes.Where(home => home.Task.ClosedAt == null || home.Task.ClosedAt >= since),
            TaskFilter.CompletedOnly => homes.Where(home => home.Task.ClosedAt != null && home.Task.ClosedAt >= since),
            _ => homes,
        };

        if (await filtering.CompileAsync(new FilterRequest(query.Where, scope, project.Id), cancellationToken) is { } passes)
            homes = homes.WherePart(home => home.Task, passes);

        return new ProjectListHomes(homes, filter, windowDays);
    }

    private async Task<int> ReadBacklogWindowDaysAsync(CancellationToken cancellationToken) =>
        await db.Organisations.Select(organisation => (int?)organisation.BacklogCompletionWindowDays).FirstOrDefaultAsync(cancellationToken)
        ?? Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;
}
