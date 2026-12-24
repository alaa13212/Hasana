using Hasana.Application.ActivityGrids;
using Hasana.Application.Deletion;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Activity grids of a project, a team and a portfolio count. The work week and time zone are those of setup, in Riyadh, three hours ahead of UTC.</summary>
public sealed class ActivityGridTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    private ActivityGridSubject Project => new(ActivityGridSubjectKind.Project, _cast.ProjectId);

    private ActivityGridSubject Art => new(ActivityGridSubjectKind.Team, _cast.ArtId);

    private ActivityGridSubject Studio => new(ActivityGridSubjectKind.Team, _cast.StudioId);

    private IPortfolioService Portfolios => _cast.Workspace.Server.Api<IPortfolioService>(_cast.Lina.Browser);

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartWithWorkersAsync(postgres);
        _cast.MoveTo(MONDAY);
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Each_kind_of_finished_work_counts_one_and_a_milestone_only_as_a_milestone()
    {
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        long declined = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Paint the hero");
        await _cast.Mona.AssignTeamAsync(declined, _cast.ArtId);
        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Sami.Browser).DeclineAsync(new DeclineForm { TaskId = declined, Reason = "Not ours." }, Ct);
        long milestone = await OwnAsync("Launch");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await SetAsync(milestone, WorkStatus.Done);
        await PostAsync(_cast.Mona, StatusUpdateValue.Complete);
        await CompleteProjectAsync(true);
        await CompleteProjectAsync(false);

        ActivityGridDay day = Assert.Single((await ReadAsync(_cast.Mona, Project)).Days);

        Assert.Equal((MONDAY, 6), (day.Day, day.Total));
        Assert.Equal(
        [
            new FinishedWorkCount(MONDAY, FinishedWorkKind.TaskClosed, 2),
            new FinishedWorkCount(MONDAY, FinishedWorkKind.MilestoneReached, 1),
            new FinishedWorkCount(MONDAY, FinishedWorkKind.StatusUpdatePosted, 1),
            new FinishedWorkCount(MONDAY, FinishedWorkKind.ProjectCompleted, 1),
            new FinishedWorkCount(MONDAY, FinishedWorkKind.ProjectReopened, 1),
        ], day.Counts);
    }

    [Fact]
    public async Task A_kind_counts_once_a_day_and_a_completion_stays_after_a_later_reopening_but_not_one_of_the_same_day()
    {
        long task = await OwnAsync("Sketch the hero");
        await SetAsync(task, WorkStatus.Done);
        await SetAsync(task, WorkStatus.ToDo);
        Assert.Empty((await ReadAsync(_cast.Mona, Project)).Days);

        await SetAsync(task, WorkStatus.Done);
        await PostAsync(_cast.Mona, StatusUpdateValue.OnTrack);
        await PostAsync(_cast.Mona, StatusUpdateValue.AtRisk);
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(_cast.Mona, Project));

        _cast.MoveTo(MONDAY.AddDays(1));
        await SetAsync(task, WorkStatus.InProgress);
        _cast.MoveTo(MONDAY.AddDays(2));
        await SetAsync(task, WorkStatus.Done);

        Assert.Equal([(MONDAY, 2), (MONDAY.AddDays(2), 1)], await TotalsAsync(_cast.Mona, Project));
    }

    [Fact]
    public async Task What_Undo_erased_does_not_count()
    {
        StatusChangeResult completed = await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        await _cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Empty((await ReadAsync(_cast.Mona, Project)).Days);
    }

    [Fact]
    public async Task A_subtask_counts_only_while_it_is_assigned_to_someone_other_than_its_parents_assignee()
    {
        long parent = await OwnAsync("Hero");
        long subtask = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Outline" }, Ct);
        await SetAsync(subtask, WorkStatus.Done);
        Assert.Empty(await TotalsAsync(_cast.Mona, Project));

        await SetAsync(subtask, WorkStatus.ToDo);
        await _cast.Sami.AssignAsync(subtask, _cast.Mona.Id);
        await SetAsync(subtask, WorkStatus.Done);
        Assert.Empty(await TotalsAsync(_cast.Mona, Project));

        await _cast.Sami.AssignAsync(parent, _cast.Sami.Id);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Mona, Project));
    }

    [Fact]
    public async Task An_agents_work_counts_and_a_rules_does_not()
    {
        RuleCast rules = new(_cast);
        await rules.MakeAsync(("On moved", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.Done));
        long section = await rules.AddSectionAsync("Finished");
        long byRule = await OwnAsync("By the rule");
        await rules.MoveAsync(byRule, section);
        Assert.Equal(WorkStatus.Done, (await rules.OutcomeAsync(byRule)).Status);
        long byAgent = await OwnAsync("By the agent");
        AgentClientCalls.Connected connected = await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser);
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        await agent.CallOkAsync("set_completed", new { taskId = byAgent, isCompleted = true });

        FinishedWorkView item = Assert.Single((await DayAsync(_cast.Mona, Project)).Items);

        Assert.Equal((FinishedWorkKind.TaskClosed, "By the agent", WorkStatus.Done, ActorKind.Agent), (item.Kind, item.Name, item.Status, item.Actor.Kind));
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Mona, Project));
    }

    [Fact]
    public async Task Nothing_of_someone_who_is_a_guest_now_counts_while_work_of_the_deactivated_stays()
    {
        TestWorkspace.Member huda = await _cast.Workspace.AddPersonToAsync("Huda Saleh", (_cast.ArtId, TeamRole.Member));
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await OwnAsync("Sketch the hero"), Status = WorkStatus.Done }, Ct);
        await huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await huda.QuickAddOwnAsync(_cast.ProjectId, "Paint the hero"), Status = WorkStatus.Done }, Ct);
        await PostAsync(huda, StatusUpdateValue.OnTrack);
        Assert.Equal([(MONDAY, 3)], await TotalsAsync(_cast.Mona, Project));

        await _cast.Lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _cast.ArtId, PersonId = huda.Id, Role = TeamRole.Guest }, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Mona, Project));

        await _cast.Workspace.Server.Api<IPersonService>(_cast.Workspace.Admin.Browser).DeactivateAsync(_cast.Mona.Id, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Sami, Project));
    }

    [Fact]
    public async Task A_team_counts_its_projects_and_the_tasks_assigned_to_it_with_the_teams_below_each_once()
    {
        long engineering = await _cast.Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member rami = await _cast.Workspace.AddPersonToAsync("Rami Odeh", (engineering, TeamRole.Lead));
        long site = await rami.CreateProjectAsync("Site", engineering);
        long lent = await rami.QuickAddAsync(site, "Draw the banner");
        await rami.AssignTeamAsync(lent, _cast.ArtId);
        await _cast.Sami.AssignAsync(lent, _cast.Mona.Id);
        await SetAsync(lent, WorkStatus.Done);
        long own = await OwnAsync("Sketch the hero");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = own, ProjectId = await _cast.Mona.CreateBacklogAsync("Ideas", _cast.ArtId) }, Ct);
        await SetAsync(own, WorkStatus.Done);
        await rami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await rami.QuickAddOwnAsync(site, "Build the page"), Status = WorkStatus.Done }, Ct);

        Assert.Equal([(MONDAY, 2)], await TotalsAsync(_cast.Omar, Art));
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(_cast.Omar, Studio));
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(_cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Team, engineering)));
    }

    [Fact]
    public async Task A_portfolio_counts_its_projects_at_any_depth_once_and_every_reader_sees_the_same_squares_with_private_work_only_a_number()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));
        long launches = await PortfolioAsync("Launches", ItemVisibility.Public);
        long hidden = await PortfolioAsync("Hidden", ItemVisibility.Private);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = launches, AddedProjectIds = [_cast.ProjectId], AddedPortfolioIds = [hidden] }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, AddedProjectIds = [secret, _cast.ProjectId] }, Ct);
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        await SetAsync(await _cast.Mona.QuickAddOwnAsync(secret, "Hide the hero"), WorkStatus.Done);
        ActivityGridSubject subject = new(ActivityGridSubjectKind.Portfolio, launches);

        ActivityGridDay outside = Assert.Single((await ReadAsync(_cast.Omar, subject)).Days);
        ActivityGridDayView listed = await DayAsync(_cast.Omar, subject);

        Assert.Equal([(MONDAY, 2)], await TotalsAsync(_cast.Mona, subject));
        Assert.Equal([new FinishedWorkCount(MONDAY, FinishedWorkKind.TaskClosed, 1), new FinishedWorkCount(MONDAY, null, 1)], outside.Counts);
        Assert.Equal("Sketch the hero", Assert.Single(listed.Items).Name);
        Assert.Equal((false, 1), (listed.HasMore, listed.PrivateCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => ReadAsync(_cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Portfolio, hidden)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => DayAsync(_cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Project, secret)));

        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, RemovedProjectIds = [secret] }, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Omar, subject));
    }

    [Fact]
    public async Task Deleted_work_drops_out_and_returns_when_it_is_restored()
    {
        long task = await OwnAsync("Sketch the hero");
        await SetAsync(task, WorkStatus.Done);
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Sami.Browser).DeleteTaskAsync(task, Ct);
        Assert.Empty(await TotalsAsync(_cast.Mona, Art));

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);

        Assert.Equal([(MONDAY, 1)], await TotalsAsync(_cast.Mona, Art));
    }

    [Fact]
    public async Task A_day_lists_its_latest_ten_newest_first_and_all_of_them_when_asked()
    {
        for (int number = 1; number <= 11; number++)
        {
            await SetAsync(await OwnAsync($"Sketch {number}"), WorkStatus.Done);
            _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await PostAsync(_cast.Mona, StatusUpdateValue.OnTrack);
        ActivityGridDayView latest = await DayAsync(_cast.Mona, Project);
        ActivityGridDayView all = await Grids(_cast.Mona).GetDayAsync(new ActivityGridDayQuery { Subject = Project, Day = MONDAY, IsWhole = true }, Ct);

        Assert.Equal((10, true), (latest.Items.Count, latest.HasMore));
        FinishedWorkView update = latest.Items[0];
        Assert.Equal((FinishedWorkKind.StatusUpdatePosted, "Spring release", "Week 1", ProjectLink.OverviewPathOf(_cast.ProjectId), _cast.Mona.Id), (update.Kind, update.Name, update.UpdateTitle, update.Path, update.Actor.Id));
        Assert.Equal("Sketch 11", latest.Items[1].Name);
        Assert.StartsWith(ProjectLink.PathOf(_cast.ProjectId) + "?task=", latest.Items[1].Path);
        Assert.Equal((12, false, "Sketch 1"), (all.Items.Count, all.HasMore, all.Items[^1].Name));
    }

    [Fact]
    public async Task It_opens_on_the_last_12_months_and_offers_the_earlier_years_that_have_activity_with_days_in_the_organisations_time_zone()
    {
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        _cast.Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero));
        await SetAsync(await OwnAsync("Paint the hero"), WorkStatus.Done);
        _cast.MoveTo(new DateOnly(2028, 1, 10));

        ActivityGridView latest = await FreshGrids().GetAsync(new ActivityGridQuery { Subject = Project }, Ct);
        ActivityGridView year = await ReadYearAsync(2026);

        Assert.Equal((new DateOnly(2027, 1, 11), new DateOnly(2028, 1, 10)), (latest.From, latest.To));
        Assert.Empty(latest.Days);
        Assert.Equal([2027, 2026], latest.Years);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), (year.From, year.To));
        Assert.Equal([MONDAY], year.Days.Select(day => day.Day));
        Assert.Equal([new DateOnly(2027, 1, 1)], (await ReadYearAsync(2027)).Days.Select(day => day.Day));
    }

    [Fact]
    public async Task A_year_not_over_a_day_to_come_and_a_kind_of_subject_that_has_no_grid_are_refused()
    {
        foreach (int year in new[] { 0, 2026, 10_000 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidActivityGrid, () => ReadYearAsync(year));

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidActivityGrid, () => ListAsync(DateOnly.MaxValue));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidActivityGrid, () => ReadAsync(_cast.Mona, new ActivityGridSubject((ActivityGridSubjectKind)9, _cast.Mona.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => ReadAsync(_cast.Mona, new ActivityGridSubject(ActivityGridSubjectKind.Team, TestWorkspace.UNKNOWN_ID)));
        Assert.Empty((await ListAsync(DateOnly.MinValue)).Items);
    }

    private Task<long> OwnAsync(string name) => _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, name);

    private Task<StatusChangeResult> SetAsync(long task, WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = status }, Ct);

    private Task PostAsync(TestWorkspace.Member author, StatusUpdateValue value) =>
        _cast.Workspace.Server.Api<IStatusUpdateService>(author.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = value, Title = "Week 1" }, Ct);

    private Task CompleteProjectAsync(bool isCompleted) => _cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId, IsCompleted = isCompleted }, Ct);

    private Task<long> PortfolioAsync(string name, ItemVisibility visibility) => Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = _cast.ArtId, Visibility = visibility }, Ct);

    private Task<ActivityGridView> ReadAsync(TestWorkspace.Member reader, ActivityGridSubject subject) => Grids(reader).GetAsync(new ActivityGridQuery { Subject = subject }, Ct);

    private Task<ActivityGridView> ReadYearAsync(int year) => FreshGrids().GetAsync(new ActivityGridQuery { Subject = Project, Year = year }, Ct);

    private Task<ActivityGridDayView> DayAsync(TestWorkspace.Member reader, ActivityGridSubject subject) => Grids(reader).GetDayAsync(new ActivityGridDayQuery { Subject = subject, Day = MONDAY }, Ct);

    private Task<ActivityGridDayView> ListAsync(DateOnly day) => Grids(_cast.Mona).GetDayAsync(new ActivityGridDayQuery { Subject = Project, Day = day }, Ct);

    private IActivityGridService Grids(TestWorkspace.Member reader) => _cast.Workspace.Server.Api<IActivityGridService>(reader.Browser);

    /// <summary>The grids as Mona reads them in a session of now, since hers ends as the clock moves on.</summary>
    private IActivityGridService FreshGrids() => _cast.Workspace.Server.Api<IActivityGridService>(_cast.Workspace.Server.CreateSessionBrowser(_cast.Mona.Id));

    private async Task<(DateOnly Day, int Total)[]> TotalsAsync(TestWorkspace.Member reader, ActivityGridSubject subject) =>
        (await ReadAsync(reader, subject)).Days.Select(day => (day.Day, day.Total)).ToArray();
}
