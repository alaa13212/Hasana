using Hasana.Application.Calendar;
using Hasana.Application.HomePages;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class WidgetProjectsService(
    HasanaDbContext db,
    IWidgetTeams widgetTeams,
    IVisibility visibility,
    IPortfolioProjectReader reader,
    IStatusOwings owings,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IWidgetProjectsService
{
    /// <summary>How many projects the list starts with.</summary>
    private const int FIRST = 10;

    public async Task<WidgetProjects> GetAsync(WidgetProjectsQuery query, CancellationToken cancellationToken)
    {
        long[] teamIds = (await widgetTeams.ReadAsync(query, cancellationToken)).Select(team => team.Id).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<ProjectPin> pins = db.ProjectPins.Where(pin => pin.PersonId == scope.PersonId);
        IQueryable<Project> readable = db.Projects.Where(scope.Projects);
        IQueryable<Project> ofTeams = db.Projects.Where(Project.IS_IN_WORK).Where(project => teamIds.Contains(project.TeamId));
        IQueryable<Project> listed = readable.Where(Project.IS_IN_WORK).Where(project => teamIds.Contains(project.TeamId) || pins.Any(pin => pin.ProjectId == project.Id));
        IQueryable<long> ordered = PressingFirst(listed, calendar.Today);
        List<long> shownIds = await (query.IsWhole ? ordered : ordered.Take(FIRST)).ToListAsync(cancellationToken);
        return new WidgetProjects(teamIds.Length > 0, await ReadRowsAsync(shownIds, calendar, cancellationToken), await listed.CountAsync(cancellationToken),
            await ofTeams.CountAsync(project => !readable.Any(allowed => allowed.Id == project.Id), cancellationToken));
    }

    /// <summary>The ids of <paramref name="projects" />, those most in need of a look first and Backlogs last.</summary>
    private IQueryable<long> PressingFirst(IQueryable<Project> projects, DateOnly today)
    {
        IQueryable<StatusUpdate> newestFirst = db.StatusUpdates.NewestFirst();
        IQueryable<Project> late = db.Projects.Where(Project.LateOn(today));
        return projects
            .Select(project => new
            {
                Project = project,
                IsBacklog = project.Kind == ProjectKind.Backlog,
                Status = newestFirst.Where(update => update.ProjectId == project.Id).Select(update => (StatusUpdateValue?)update.Value).FirstOrDefault(),
                IsLate = late.Any(item => item.Id == project.Id),
            })
            .OrderBy(row => row.IsBacklog)
            .ThenByDescending(row => row.Status == StatusUpdateValue.OffTrack)
            .ThenByDescending(row => row.Status == StatusUpdateValue.AtRisk)
            .ThenByDescending(row => row.IsLate)
            .ThenBy(row => row.Project.TargetFinish == null)
            .ThenBy(row => row.Project.TargetFinish)
            .ThenBy(row => row.Project.Name)
            .ThenBy(row => row.Project.Id)
            .Select(row => row.Project.Id);
    }

    /// <summary>The rows of the projects with <paramref name="projectIds" />, in their order.</summary>
    private async Task<IReadOnlyList<WidgetProjectRow>> ReadRowsAsync(List<long> projectIds, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0)
            return [];

        IQueryable<Project> projects = db.Projects.Where(project => projectIds.Contains(project.Id));
        Dictionary<long, PortfolioProjectReadout> readouts = (await reader.ReadAsync(projects, cancellationToken)).ToDictionary(readout => readout.Project.Id);
        HashSet<long> lateIds = (await owings.ReadAsync(projects, calendar, cancellationToken)).Where(owed => owed.Owing.IsLate).Select(owed => owed.Project.Id).ToHashSet();
        Dictionary<long, StatusUpdateSummary> latest = await ReadLatestUpdatesAsync(projectIds, cancellationToken);
        return projectIds.Where(readouts.ContainsKey).Select(id => WidgetProjectRow.From(readouts[id], new WidgetProjectStatus(latest.GetValueOrDefault(id), lateIds.Contains(id)))).ToList();
    }

    /// <summary>The latest Status update of each of the projects with <paramref name="projectIds" /> that has one, by the project's id.</summary>
    private async Task<Dictionary<long, StatusUpdateSummary>> ReadLatestUpdatesAsync(List<long> projectIds, CancellationToken cancellationToken)
    {
        IQueryable<StatusUpdate> newestFirst = db.StatusUpdates.NewestFirst();
        Dictionary<long, long> projectOf = await db.Projects.Where(project => projectIds.Contains(project.Id))
            .Select(project => new { project.Id, UpdateId = newestFirst.Where(update => update.ProjectId == project.Id).Select(update => (long?)update.Id).FirstOrDefault() })
            .Where(project => project.UpdateId != null)
            .ToDictionaryAsync(project => project.UpdateId!.Value, project => project.Id, cancellationToken);
        long[] updateIds = projectOf.Keys.ToArray();
        List<StatusUpdateSummary> updates = await db.StatusUpdates.AsNoTracking().Where(update => updateIds.Contains(update.Id)).Select(StatusUpdateSummary.FROM_STATUS_UPDATE).ToListAsync(cancellationToken);
        return updates.ToDictionary(update => projectOf[update.Id]);
    }
}
