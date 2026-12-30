using Hasana.Application.Capacity;
using Hasana.Application.HomePages;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Capacity;
using Hasana.Domain.Views;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Reports;

namespace Hasana.Server.Client.Reading;

/// <summary><see cref="IPageReads" /> with the same questions the pages ask.</summary>
internal sealed class PageReads(
    IProjectService projects,
    IProjectOverviewService overviews,
    ISavedViewService views,
    IMyWorkService work,
    IPersonPageService people,
    ITeamService teams,
    IWeeklyCapacityService capacities,
    IReportService reports,
    IWidgetNumbersService numbers,
    IPortfolioService portfolios) : IPageReads
{
    public Task ReadAsync(OpenableAddress address) => address.IsNarrowed ? Task.CompletedTask : (address.Root, address.Id, address.Rest) switch
    {
        (MyTasksPage.ROUTE, null, null) => ReadMyTasksAsync(address.View),
        (ProjectsPage.ROUTE, null, null) => Task.WhenAll(teams.GetTeamsAsync(CancellationToken.None), projects.GetProjectsAsync(CancellationToken.None)),
        (ProjectLink.ROOT, { } projectId, null) => ReadProjectAsync(projectId, address.View),
        (ProjectLink.ROOT, { } projectId, ProjectLink.SETTINGS_SEGMENT) => projects.GetProjectSettingsAsync(projectId, CancellationToken.None),
        (PersonLink.ROOT, { } personId, null) => people.GetPageAsync(new PersonPageQuery { PersonId = personId }, CancellationToken.None),
        (TeamsPage.ROUTE, null, null) => ReadTeamsAsync(),
        (TeamsPage.ROUTE, { } teamId, null) => ReadTeamAsync(teamId),
        (TeamsPage.ROUTE, { } teamId, TeamReportPage.SEGMENT) => Task.WhenAll(teams.GetTeamsAsync(CancellationToken.None), reports.GetTeamAsync(teamId, new ReportQuery { Period = ReportAddress.ReadPeriod(null), By = ReportAddress.ReadGrouping(null) }, CancellationToken.None)),
        (PortfoliosPage.ROUTE, null, null) => Task.WhenAll(teams.GetTeamsAsync(CancellationToken.None), portfolios.GetPortfoliosAsync(CancellationToken.None)),
        (PortfoliosPage.ROUTE, { } portfolioId, null) => portfolios.GetPortfolioAsync(portfolioId, CancellationToken.None),
        _ => Task.CompletedTask,
    };

    /// <summary>Reads My Tasks as the page asks for them at first, and as its default has them filtered.</summary>
    private async Task ReadMyTasksAsync(string? view)
    {
        if (LayoutAddress.Read(view) == ViewLayout.Calendar)
            return;

        Task<PageDefault?> saved = views.TryGetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.MyTasks });
        await Task.WhenAll(saved, work.GetMyTasksAsync(new MyTasksQuery(), CancellationToken.None));
        if (view is null && (await saved)?.View?.Settings is { Layout: not ViewLayout.Calendar, Where: { } where })
            await work.GetMyTasksAsync(new MyTasksQuery { Where = where }, CancellationToken.None);
    }

    /// <summary>Reads a project as its page asks for it at first, and as its default shows it.</summary>
    private async Task ReadProjectAsync(long projectId, string? view)
    {
        ProjectQuery query = ProjectPageQuery.Of(projectId, new SavedViewSettings { Layout = LayoutAddress.Read(view) });
        query.IsHeaderOnly = view is ProjectLink.OVERVIEW_VIEW or ProjectLink.DECISIONS_VIEW or ProjectLink.REPORT_VIEW;
        Task<PageDefault?> saved = views.TryGetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = projectId });
        await Task.WhenAll(saved, projects.GetProjectAsync(query, CancellationToken.None), view == ProjectLink.OVERVIEW_VIEW ? overviews.GetOverviewAsync(projectId, CancellationToken.None) : Task.CompletedTask);
        if (view is null && (await saved)?.View?.Settings is { } settings && ProjectPageQuery.IsAskedAnewFor(settings))
            await Task.WhenAll(ReadDefaultAsync(projectId, settings), settings.Layout == ViewLayout.Overview ? overviews.GetOverviewAsync(projectId, CancellationToken.None) : Task.CompletedTask);
    }

    private Task ReadDefaultAsync(long projectId, SavedViewSettings settings)
    {
        ProjectQuery query = ProjectPageQuery.Of(projectId, settings);
        query.IsHeaderOnly = settings.Layout == ViewLayout.Overview;
        return projects.GetProjectAsync(query, CancellationToken.None);
    }

    /// <summary>Reads the list of teams with who is in each and how much work it has.</summary>
    private async Task ReadTeamsAsync()
    {
        Task<IReadOnlyList<TeamRoster>> rosters = teams.GetRostersAsync(CancellationToken.None);
        TeamList list = await teams.GetTeamsAsync(CancellationToken.None);
        await Task.WhenAll(rosters, numbers.GetTeamsAsync(new WidgetTeamsQuery { TeamIds = list.Teams.Select(team => team.Id).ToList() }, CancellationToken.None));
    }

    /// <summary>Reads a team as its page does, its Weekly capacities only for a reader who may set them.</summary>
    private async Task ReadTeamAsync(long teamId)
    {
        Task<TeamList> list = teams.GetTeamsAsync(CancellationToken.None);
        await Task.WhenAll(list, teams.GetMembersAsync(teamId, CancellationToken.None), projects.GetProjectsAsync(CancellationToken.None), people.GetTeamWorkAsync(teamId, CancellationToken.None),
            numbers.GetTeamsAsync(new WidgetTeamsQuery { TeamIds = [teamId] }, CancellationToken.None));
        if ((await list).Teams.FirstOrDefault(team => team.Id == teamId) is { } team && WeeklyCapacityOverride.MayBeSetBy(team.Rights))
            await capacities.GetForTeamAsync(teamId, CancellationToken.None);
    }
}
