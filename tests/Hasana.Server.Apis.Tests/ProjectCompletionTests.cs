using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectCompletionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;

    private IPortfolioService Portfolios => _workspace.Server.Api<IPortfolioService>(_sami.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Complete_update_completes_the_project_with_its_open_tasks_and_any_other_status_reopens_it()
    {
        long open = await _mona.QuickAddAsync(_project, "Poster");

        await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));

        Assert.True(await IsCompletedAsync());
        Assert.Equal(WorkStatus.ToDo, (await _mona.Tasks.GetTaskAsync(open, Ct)).Status);
        await PostAsync(_sami, new Post(StatusUpdateValue.Complete, "Still shipped"));
        Assert.True(await IsCompletedAsync());

        foreach (StatusUpdateValue value in new[] { StatusUpdateValue.OnTrack, StatusUpdateValue.AtRisk, StatusUpdateValue.OffTrack, StatusUpdateValue.OnHold, StatusUpdateValue.Dropped })
        {
            await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Done again"));
            await PostAsync(_sami, new Post(value, "Back at it"));
            Assert.False(await IsCompletedAsync());
        }
    }

    [Fact]
    public async Task Completing_and_reopening_are_in_the_Project_activity_once_each()
    {
        await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));
        await PostAsync(_sami, new Post(StatusUpdateValue.Complete, "Still shipped"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await PostAsync(_sami, new Post(StatusUpdateValue.OnHold, "Paused"));
        await PostAsync(_sami, new Post(StatusUpdateValue.OnTrack, "Moving"));

        Assert.Equal(
            [
                (ProjectActivityKind.StatusUpdatePosted, "Sami Nasser"), (ProjectActivityKind.Reopened, "Sami Nasser"), (ProjectActivityKind.StatusUpdatePosted, "Sami Nasser"),
                (ProjectActivityKind.StatusUpdatePosted, "Sami Nasser"), (ProjectActivityKind.Completed, "Mona Al-Saud"), (ProjectActivityKind.StatusUpdatePosted, "Mona Al-Saud"),
                (ProjectActivityKind.Made, "Mona Al-Saud"),
            ],
            (await ActivityAsync()).Select(entry => (entry.Kind, entry.Actor.Name)));
    }

    [Fact]
    public async Task Completing_by_hand_needs_a_Complete_latest_update_and_reopening_needs_none()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectCompletionNeedsCompleteUpdate, () => SetCompletedAsync(_mona, true));
        await PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Week one"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectCompletionNeedsCompleteUpdate, () => SetCompletedAsync(_mona, true));
        await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));

        await SetCompletedAsync(_sami, false);
        Assert.False(await IsCompletedAsync());
        await SetCompletedAsync(_sami, false);
        await SetCompletedAsync(_mona, true);
        Assert.True(await IsCompletedAsync());
        await SetCompletedAsync(_mona, true);

        Assert.Equal([ProjectActivityKind.Completed, ProjectActivityKind.Reopened, ProjectActivityKind.Completed],
            (await ActivityAsync()).Where(entry => entry.Kind is ProjectActivityKind.Completed or ProjectActivityKind.Reopened).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task Editing_the_completing_update_to_another_status_reopens_the_project_and_other_edits_keep_it_completed()
    {
        long earlier = await PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Week one"));
        long completing = await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));

        await EditAsync(_sami, new Edit(earlier, StatusUpdateValue.AtRisk, "Week one"));
        await EditAsync(_sami, new Edit(completing, StatusUpdateValue.Complete, "Shipped at last"));
        Assert.True(await IsCompletedAsync());

        await EditAsync(_sami, new Edit(completing, StatusUpdateValue.OffTrack, "Shipped at last"));

        Assert.False(await IsCompletedAsync());
        Assert.Equal((ProjectActivityKind.Reopened, "Sami Nasser"), (await ActivityAsync()).Select(entry => (entry.Kind, entry.Actor.Name)).First());
        await EditAsync(_sami, new Edit(completing, StatusUpdateValue.Complete, "Shipped at last"));
        Assert.False(await IsCompletedAsync());
    }

    [Fact]
    public async Task Deleting_the_completing_update_reopens_the_project_and_deleting_an_earlier_one_does_not()
    {
        long earlier = await PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Week one"));
        long completing = await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));

        await Updates(_sami).DeleteAsync(earlier, Ct);
        Assert.True(await IsCompletedAsync());

        await Updates(_sami).DeleteAsync(completing, Ct);

        Assert.False(await IsCompletedAsync());
        Assert.Equal([ProjectActivityKind.StatusUpdateDeleted, ProjectActivityKind.Reopened], (await ActivityAsync()).Take(2).Select(entry => entry.Kind).Order());
    }

    [Fact]
    public async Task Archiving_and_unarchiving_are_in_the_Project_activity_once_each()
    {
        await SetArchivedAsync(_mona, new ProjectArchiveForm { ProjectId = _project, IsArchived = true });
        await SetArchivedAsync(_sami, new ProjectArchiveForm { ProjectId = _project, IsArchived = true });
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await SetArchivedAsync(_sami, new ProjectArchiveForm { ProjectId = _project, IsArchived = false });
        await SetArchivedAsync(_mona, new ProjectArchiveForm { ProjectId = _project, IsArchived = false });

        Assert.Equal([(ProjectActivityKind.Unarchived, "Sami Nasser"), (ProjectActivityKind.Archived, "Mona Al-Saud")],
            (await ActivityAsync()).Where(entry => entry.Kind is ProjectActivityKind.Archived or ProjectActivityKind.Unarchived).Select(entry => (entry.Kind, entry.Actor.Name)));
    }

    [Fact]
    public async Task A_Backlog_never_completes()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateNeedsDeliveryProject, () => _mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = backlog, IsCompleted = true }, Ct));
    }

    [Fact]
    public async Task An_archived_project_leaves_the_active_projects_and_the_filter_builder_s_project_choice()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);

        await SetArchivedAsync(_mona, new ProjectArchiveForm { ProjectId = backlog, IsArchived = true });

        long[] ours = [_project, backlog];
        Assert.Equal([_project], (await _mona.Projects.GetActiveProjectsAsync(Ct)).Select(project => project.Id).Intersect(ours));
        Assert.Equal([_project], (await _workspace.Server.Api<ITaskFilterService>(_mona.Browser).GetChoicesAsync(null, Ct)).Projects.Where(project => !project.IsArchived).Select(project => project.Id).Intersect(ours));
        Assert.Equal(ours.Order(), (await _mona.Projects.GetProjectsAsync(Ct)).Select(project => project.Id).Intersect(ours).Order());
    }

    [Fact]
    public async Task Only_who_works_on_the_team_s_projects_completes_reopens_and_archives()
    {
        await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));

        foreach (TestWorkspace.Member outsider in new[] { _omar, _guest })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetCompletedAsync(outsider, false));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => SetArchivedAsync(outsider, new ProjectArchiveForm { ProjectId = _project, IsArchived = true }));
        }

        Assert.True(await IsCompletedAsync());
        Assert.False((await SummaryAsync(_project)).IsArchived);
    }

    [Fact]
    public async Task Any_project_archives_and_still_opens_changes_and_counts_its_tasks()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);
        long task = await _mona.QuickAddAsync(backlog, "Sweep the studio");
        await _mona.AssignAsync(task, _mona.Id);

        await SetArchivedAsync(_mona, new ProjectArchiveForm { ProjectId = backlog, IsArchived = true });
        await SetArchivedAsync(_sami, new ProjectArchiveForm { ProjectId = _project, IsArchived = true });

        Assert.True((await SummaryAsync(backlog)).IsArchived);
        Assert.True((await SummaryAsync(_project)).IsArchived);
        ProjectDetail opened = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog }, Ct);
        Assert.True(opened.IsArchived);
        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = backlog, Name = "Later" }, Ct);
        await _mona.QuickAddAsync(backlog, "Mop");
        Assert.Contains((await _workspace.Server.Api<IMyWorkService>(_mona.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct)).YourMove, row => row.Task.Id == task);
        Assert.Contains((await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = "Sweep" }, Ct)).Tasks.Items, row => row.Id == task);

        await SetArchivedAsync(_mona, new ProjectArchiveForm { ProjectId = backlog, IsArchived = false });
        Assert.False((await SummaryAsync(backlog)).IsArchived);
    }

    [Fact]
    public async Task The_project_list_and_search_tell_the_latest_status_and_the_dates()
    {
        _project = await _mona.CreateProjectAsync("Harbour lights festival", _art);
        Assert.Null((await SummaryAsync(_project)).Status.Value);

        await PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Fine"));
        await PostAsync(_mona, new Post(StatusUpdateValue.AtRisk, "Less fine"));
        DateOnly start = new(2031, 3, 3);
        await _mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = _project, Start = new DateUpdate(start), TargetFinish = new DateUpdate(start.AddDays(30)) }, Ct);

        ProjectSummary listed = await SummaryAsync(_project);
        Assert.Equal((StatusUpdateValue.AtRisk, start, start.AddDays(30)), (listed.Status.Value, listed.StartDate, listed.TargetFinish));
        ProjectSummary found = (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = listed.Name, Kind = SearchKind.Project }, Ct)).Projects.Items.Single(project => project.Id == _project);
        Assert.Equal((listed.Status, listed.StartDate, listed.TargetFinish), (found.Status, found.StartDate, found.TargetFinish));
    }

    [Fact]
    public async Task A_project_reopened_after_its_Complete_update_has_no_status_anywhere_until_the_next_one()
    {
        long portfolio = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
        long programme = await Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Programme", TeamId = _art }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolio, AddedProjectIds = [_project] }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = programme, AddedPortfolioIds = [portfolio] }, Ct);
        Assert.Equal((null, null), await StatusEverywhereAsync(programme, portfolio));

        await PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Week one"));
        long completing = await PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Shipped"));
        Assert.Equal((StatusUpdateValue.Complete, null), await StatusEverywhereAsync(programme, portfolio));

        await SetCompletedAsync(_mona, false);

        Assert.Equal((null, StatusGap.SinceReopening), await StatusEverywhereAsync(programme, portfolio));
        Assert.Equal((completing, StatusUpdateValue.Complete), (await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).Latest is { Summary: var latest } ? (latest.Id, latest.Value) : default);

        await PostAsync(_mona, new Post(StatusUpdateValue.AtRisk, "Back at it"));
        Assert.Equal((StatusUpdateValue.AtRisk, null), await StatusEverywhereAsync(programme, portfolio));
    }

    [Fact]
    public async Task Two_completing_at_once_record_it_once()
    {
        for (int round = 0; round < 5; round++)
        {
            await Task.WhenAll(PostAsync(_mona, new Post(StatusUpdateValue.Complete, "Left")), PostAsync(_sami, new Post(StatusUpdateValue.Complete, "Right")));
            await Task.WhenAll(PostAsync(_mona, new Post(StatusUpdateValue.OnTrack, "Left")), PostAsync(_sami, new Post(StatusUpdateValue.AtRisk, "Right")));
        }

        IReadOnlyList<ProjectActivityView> activity = await ActivityAsync();
        Assert.Equal((5, 5), (activity.Count(entry => entry.Kind == ProjectActivityKind.Completed), activity.Count(entry => entry.Kind == ProjectActivityKind.Reopened)));
    }

    /// <summary>The project's status and what leaves it without one, once every list, page, filter and count that shows one is seen to agree.</summary>
    private async Task<(StatusUpdateValue? Status, StatusGap? Gap)> StatusEverywhereAsync(long programmeId, long portfolioId)
    {
        ISearchService search = _workspace.Server.Api<ISearchService>(_mona.Browser);
        ProjectSummary listed = await SummaryAsync(_project);
        ProjectSummary active = (await _mona.Projects.GetActiveProjectsAsync(Ct)).Single(project => project.Id == _project);
        ProjectSummary found = (await search.SearchAsync(new SearchForm { Text = "find:projects Spring release" }, Ct)).Projects.Items.Single(project => project.Id == _project);
        ProjectHeadline overview = (await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_project, Ct)).Headline!;
        ProjectHeadline row = Assert.Single((await Portfolios.GetPortfolioAsync(portfolioId, Ct)).Projects).Headline;
        ProjectStatusReadout header = (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, IsHeaderOnly = true }, Ct)).Status;
        ProjectStatusReadout page = (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Status;
        Assert.All([active.Status, found.Status, overview.Status, row.Status, header, page], other => Assert.Equal(listed.Status, other));

        string typed = listed.Status.Value switch { StatusUpdateValue.Complete => "complete", StatusUpdateValue.AtRisk => "at-risk", _ => "none" };
        foreach (string asked in new[] { "complete", "at-risk", "none" })
            Assert.Equal(asked == typed, (await search.SearchAsync(new SearchForm { Text = $"find:projects status:{asked} Spring release" }, Ct)).Projects.Items.Any(project => project.Id == _project));

        PortfolioRollup rollup = Assert.Single((await Portfolios.GetPortfolioAsync(programmeId, Ct)).Portfolios).Rollup;
        Assert.Equal((listed.Status.Value is null ? 1 : 0, listed.Status.Value == StatusUpdateValue.Complete ? 1 : 0), (rollup.UnsaidCount, rollup.EndedCount));
        return (listed.Status.Value, listed.Status.Gap);
    }

    private Task<long> PostAsync(TestWorkspace.Member by, Post post) =>
        _workspace.Server.Api<IStatusUpdateService>(by.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = post.Value, Title = post.Title }, Ct);

    private IStatusUpdateService Updates(TestWorkspace.Member by) => _workspace.Server.Api<IStatusUpdateService>(by.Browser);

    private async Task EditAsync(TestWorkspace.Member by, Edit edit)
    {
        StatusUpdateContent<StatusUpdateValue> seen = StatusUpdateContent<StatusUpdateValue>.Of(await Updates(by).GetStatusUpdateAsync(edit.StatusUpdateId, Ct));
        await Updates(by).EditAsync(new StatusUpdateEditForm { StatusUpdateId = edit.StatusUpdateId, Previous = seen, Value = edit.Value, Title = edit.Title }, Ct);
    }

    private Task SetCompletedAsync(TestWorkspace.Member by, bool isCompleted) =>
        by.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _project, IsCompleted = isCompleted }, Ct);

    private static Task SetArchivedAsync(TestWorkspace.Member by, ProjectArchiveForm form) => by.Projects.SetArchivedAsync(form, Ct);

    private async Task<bool> IsCompletedAsync() => (await SummaryAsync(_project)).IsCompleted;

    private async Task<ProjectSummary> SummaryAsync(long projectId) => (await _mona.Projects.GetProjectsAsync(Ct)).Single(project => project.Id == projectId);

    private Task<IReadOnlyList<ProjectActivityView>> ActivityAsync() => _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);

    private sealed record Edit(long StatusUpdateId, StatusUpdateValue Value, string Title);

    private sealed record Post(StatusUpdateValue Value, string Title);
}
