using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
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
        ListCompletion completion = await ReadCompletionAsync(request, cancellationToken);
        IQueryable<TaskHome> homes = db.TaskHomes.AsNoTracking().Where(home => home.ProjectId == project.Id);
        TaskFilter applied = AskedCompletion.Applied(completion.Filter, query.Where);
        if (completion.ShownBy(applied) is { } shown)
            homes = homes.WherePart(home => home.Task, shown);

        if (await filtering.CompileAsync(new FilterRequest(query.Where, scope, project.Id), cancellationToken) is { } passes)
            homes = homes.WherePart(home => home.Task, passes);

        return new ProjectListHomes(homes, completion.Filter, completion.WindowDays) { Applied = applied, OwnWindowDays = completion.OwnWindowDays };
    }

    public async Task<ListCompletion> ReadCompletionAsync(ProjectListRequest request, CancellationToken cancellationToken)
    {
        (Project project, ProjectQuery query, _) = request;
        TaskFilter filter = query.Filter ?? Project.DefaultFilterOf(project.Kind, query.Layout);
        bool isWindowed = filter is TaskFilter.OpenAndRecentlyClosed or TaskFilter.CompletedOnly;
        int? ownWindowDays = isWindowed || query.WindowDays is not null ? await db.ReadBacklogWindowDaysAsync(cancellationToken) : null;
        int windowDays = query.WindowDays ?? ownWindowDays ?? Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;
        DateTimeOffset since = query.Since is { } day ? (await calendar.ReadCalendarAsync(clock, cancellationToken)).StartOf(day) : clock.GetUtcNow().DaysBefore(windowDays);
        return new ListCompletion(filter, windowDays, ownWindowDays, since);
    }
}
