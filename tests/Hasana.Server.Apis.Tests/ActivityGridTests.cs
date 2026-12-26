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

/// <summary>What the Activity grids of a project, a team, a portfolio and the organisation count. The work week and time zone are those of setup, in Riyadh, three hours ahead of UTC.</summary>
public sealed class ActivityGridTests(PostgresContainer postgres) : ArtTeamWorkTestsBase(postgres)
{
    private ActivityGridSubject Project => new(ActivityGridSubjectKind.Project, Cast.ProjectId);

    private ActivityGridSubject Art => new(ActivityGridSubjectKind.Team, Cast.ArtId);

    private ActivityGridSubject Studio => new(ActivityGridSubjectKind.Team, Cast.StudioId);

    private IPortfolioService Portfolios => Cast.Workspace.Server.Api<IPortfolioService>(Cast.Lina.Browser);

    [Fact]
    public async Task Each_kind_of_finished_work_counts_one_and_a_milestone_only_as_a_milestone()
    {
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        long declined = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Paint the hero");
        await Cast.Mona.AssignTeamAsync(declined, Cast.ArtId);
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Sami.Browser).DeclineAsync(new DeclineForm { TaskId = declined, Reason = "Not ours." }, Ct);
        long milestone = await OwnAsync("Launch");
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await SetAsync(milestone, WorkStatus.Done);
        await PostAsync(Cast.Mona, StatusUpdateValue.Complete);
        await CompleteProjectAsync(true);
        await CompleteProjectAsync(false);

        ActivityGridDay day = Assert.Single((await ReadAsync(Cast.Mona, Project)).Days);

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
        Assert.Empty((await ReadAsync(Cast.Mona, Project)).Days);

        await SetAsync(task, WorkStatus.Done);
        await PostAsync(Cast.Mona, StatusUpdateValue.OnTrack);
        await PostAsync(Cast.Mona, StatusUpdateValue.AtRisk);
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(Cast.Mona, Project));

        Cast.MoveTo(MONDAY.AddDays(1));
        await SetAsync(task, WorkStatus.InProgress);
        Cast.MoveTo(MONDAY.AddDays(2));
        await SetAsync(task, WorkStatus.Done);

        Assert.Equal([(MONDAY, 2), (MONDAY.AddDays(2), 1)], await TotalsAsync(Cast.Mona, Project));
    }

    [Fact]
    public async Task What_Undo_erased_does_not_count()
    {
        StatusChangeResult completed = await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        await Cast.Mona.Undo.UndoAsync(completed.UndoToken!.Value, Ct);

        Assert.Empty((await ReadAsync(Cast.Mona, Project)).Days);
    }

    [Fact]
    public async Task A_subtask_counts_only_while_it_is_assigned_to_someone_other_than_its_parents_assignee()
    {
        long parent = await OwnAsync("Hero");
        long subtask = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Outline" }, Ct);
        await SetAsync(subtask, WorkStatus.Done);
        Assert.Empty(await TotalsAsync(Cast.Mona, Project));

        await SetAsync(subtask, WorkStatus.ToDo);
        await Cast.Sami.AssignAsync(subtask, Cast.Mona.Id);
        await SetAsync(subtask, WorkStatus.Done);
        Assert.Empty(await TotalsAsync(Cast.Mona, Project));

        await Cast.Sami.AssignAsync(parent, Cast.Sami.Id);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Mona, Project));
    }

    [Fact]
    public async Task An_agents_work_counts_and_a_rules_does_not()
    {
        RuleCast rules = new(Cast);
        await rules.MakeAsync(("On moved", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.Done));
        long section = await rules.AddSectionAsync("Finished");
        long byRule = await OwnAsync("By the rule");
        await rules.MoveAsync(byRule, section);
        Assert.Equal(WorkStatus.Done, (await rules.OutcomeAsync(byRule)).Status);
        long byAgent = await OwnAsync("By the agent");
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        await agent.CallOkAsync("set_completed", new { taskId = byAgent, isCompleted = true });

        FinishedWorkView item = Assert.Single((await DayAsync(Cast.Mona, Project)).Items);

        Assert.Equal((FinishedWorkKind.TaskClosed, "By the agent", WorkStatus.Done, ActorKind.Agent), (item.Kind, item.Name, item.Status, item.Actor.Kind));
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Mona, Project));
    }

    [Fact]
    public async Task Nothing_of_someone_who_is_a_guest_now_counts_while_work_of_the_deactivated_stays()
    {
        TestWorkspace.Member huda = await Cast.Workspace.AddPersonToAsync("Huda Saleh", (Cast.ArtId, TeamRole.Member));
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await OwnAsync("Sketch the hero"), Status = WorkStatus.Done }, Ct);
        await huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await huda.QuickAddOwnAsync(Cast.ProjectId, "Paint the hero"), Status = WorkStatus.Done }, Ct);
        await PostAsync(huda, StatusUpdateValue.OnTrack);
        Assert.Equal([(MONDAY, 3)], await TotalsAsync(Cast.Mona, Project));

        await Cast.Lina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = huda.Id, Role = TeamRole.Guest }, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Mona, Project));

        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Mona.Id, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Sami, Project));
    }

    [Fact]
    public async Task A_team_counts_its_projects_and_the_tasks_assigned_to_it_with_the_teams_below_each_once()
    {
        long engineering = await Cast.Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member rami = await Cast.Workspace.AddPersonToAsync("Rami Odeh", (engineering, TeamRole.Lead));
        long site = await rami.CreateProjectAsync("Site", engineering);
        long lent = await rami.QuickAddAsync(site, "Draw the banner");
        await rami.AssignTeamAsync(lent, Cast.ArtId);
        await Cast.Sami.AssignAsync(lent, Cast.Mona.Id);
        await SetAsync(lent, WorkStatus.Done);
        long own = await OwnAsync("Sketch the hero");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = own, ProjectId = await Cast.Mona.CreateBacklogAsync("Ideas", Cast.ArtId) }, Ct);
        await SetAsync(own, WorkStatus.Done);
        await rami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await rami.QuickAddOwnAsync(site, "Build the page"), Status = WorkStatus.Done }, Ct);

        Assert.Equal([(MONDAY, 2)], await TotalsAsync(Cast.Omar, Art));
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(Cast.Omar, Studio));
        Assert.Equal([(MONDAY, 2)], await TotalsAsync(Cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Team, engineering)));
    }

    [Fact]
    public async Task A_portfolio_counts_its_projects_at_any_depth_once_and_every_reader_sees_the_same_squares_with_private_work_only_a_number()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret", (Cast.ArtId, ItemVisibility.Private));
        long launches = await PortfolioAsync("Launches", ItemVisibility.Public);
        long hidden = await PortfolioAsync("Hidden", ItemVisibility.Private);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = launches, AddedProjectIds = [Cast.ProjectId], AddedPortfolioIds = [hidden] }, Ct);
        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, AddedProjectIds = [secret, Cast.ProjectId] }, Ct);
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        await SetAsync(await Cast.Mona.QuickAddOwnAsync(secret, "Hide the hero"), WorkStatus.Done);
        ActivityGridSubject subject = new(ActivityGridSubjectKind.Portfolio, launches);

        ActivityGridDay outside = Assert.Single((await ReadAsync(Cast.Omar, subject)).Days);
        ActivityGridDayView listed = await DayAsync(Cast.Omar, subject);

        Assert.Equal([(MONDAY, 2)], await TotalsAsync(Cast.Mona, subject));
        Assert.Equal([new FinishedWorkCount(MONDAY, FinishedWorkKind.TaskClosed, 1), new FinishedWorkCount(MONDAY, null, 1)], outside.Counts);
        Assert.Equal("Sketch the hero", Assert.Single(listed.Items).Name);
        Assert.Equal((false, 1), (listed.HasMore, listed.PrivateCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => ReadAsync(Cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Portfolio, hidden)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => DayAsync(Cast.Omar, new ActivityGridSubject(ActivityGridSubjectKind.Project, secret)));

        await Portfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, RemovedProjectIds = [secret] }, Ct);
        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Omar, subject));
    }

    [Fact]
    public async Task The_organisations_grid_counts_the_work_of_every_team_and_gives_private_work_only_a_number()
    {
        long elsewhere = await Cast.Workspace.CreateTeamAsync("Sales");
        TestWorkspace.Member seller = await Cast.Workspace.AddPersonToAsync("Huda Nasser", (elsewhere, TeamRole.Member));
        long secret = await seller.CreateProjectAsync("Secret deal", (elsewhere, ItemVisibility.Private));
        Assert.Empty((await ReadAsync(Cast.Omar, ActivityGridSubject.Organisation)).Days);

        long task = await OwnAsync("Sketch the hero");
        await SetAsync(task, WorkStatus.Done);
        await seller.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await seller.QuickAddOwnAsync(secret, "Close the deal"), Status = WorkStatus.Done }, Ct);
        await Cast.Workspace.Server.Api<IStatusUpdateService>(seller.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = secret, Value = StatusUpdateValue.OnTrack, Title = "Week 1" }, Ct);

        ActivityGridDay day = Assert.Single((await ReadAsync(Cast.Omar, ActivityGridSubject.Organisation)).Days);
        ActivityGridDayView listed = await DayAsync(Cast.Omar, ActivityGridSubject.Organisation);

        Assert.Equal([new FinishedWorkCount(MONDAY, FinishedWorkKind.TaskClosed, 1), new FinishedWorkCount(MONDAY, null, 2)], day.Counts);
        FinishedWorkView item = Assert.Single(listed.Items);
        Assert.Equal(("Sketch the hero", task, 2), (item.Name, item.TaskId, listed.PrivateCount));
    }

    [Fact]
    public async Task Deleted_work_drops_out_and_returns_when_it_is_restored()
    {
        long task = await OwnAsync("Sketch the hero");
        await SetAsync(task, WorkStatus.Done);
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteTaskAsync(task, Ct);
        Assert.Empty(await TotalsAsync(Cast.Mona, Art));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);

        Assert.Equal([(MONDAY, 1)], await TotalsAsync(Cast.Mona, Art));
    }

    [Fact]
    public async Task A_day_lists_its_latest_ten_newest_first_and_all_of_them_when_asked()
    {
        for (int number = 1; number <= 11; number++)
        {
            await SetAsync(await OwnAsync($"Sketch {number}"), WorkStatus.Done);
            Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        await PostAsync(Cast.Mona, StatusUpdateValue.OnTrack);
        ActivityGridDayView latest = await DayAsync(Cast.Mona, Project);
        ActivityGridDayView all = await Grids(Cast.Mona).GetDayAsync(new ActivityGridDayQuery { Subject = Project, Day = MONDAY, IsWhole = true }, Ct);

        Assert.Equal((10, true), (latest.Items.Count, latest.HasMore));
        FinishedWorkView update = latest.Items[0];
        Assert.Equal((FinishedWorkKind.StatusUpdatePosted, "Spring release", "Week 1", ProjectLink.OverviewPathOf(Cast.ProjectId), Cast.Mona.Id), (update.Kind, update.Name, update.UpdateTitle, update.Path, update.Actor.Id));
        Assert.Equal("Sketch 11", latest.Items[1].Name);
        Assert.StartsWith(ProjectLink.PathOf(Cast.ProjectId) + "?task=", latest.Items[1].Path);
        Assert.Equal((12, false, "Sketch 1"), (all.Items.Count, all.HasMore, all.Items[^1].Name));
    }

    [Fact]
    public async Task It_opens_on_the_last_12_months_and_offers_the_earlier_years_that_have_activity_with_days_in_the_organisations_time_zone()
    {
        await SetAsync(await OwnAsync("Sketch the hero"), WorkStatus.Done);
        Cast.Workspace.Server.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero));
        await SetAsync(await OwnAsync("Paint the hero"), WorkStatus.Done);
        Cast.MoveTo(new DateOnly(2028, 1, 10));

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
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidActivityGrid, () => ReadAsync(Cast.Mona, new ActivityGridSubject((ActivityGridSubjectKind)9, Cast.Mona.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => ReadAsync(Cast.Mona, new ActivityGridSubject(ActivityGridSubjectKind.Team, TestWorkspace.UNKNOWN_ID)));
        Assert.Empty((await ListAsync(DateOnly.MinValue)).Items);
    }

    private Task<long> OwnAsync(string name) => Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, name);

    private Task<StatusChangeResult> SetAsync(long task, WorkStatus status) => Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = status }, Ct);

    private Task PostAsync(TestWorkspace.Member author, StatusUpdateValue value) =>
        Cast.Workspace.Server.Api<IStatusUpdateService>(author.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = value, Title = "Week 1" }, Ct);

    private Task CompleteProjectAsync(bool isCompleted) => Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId, IsCompleted = isCompleted }, Ct);

    private Task<long> PortfolioAsync(string name, ItemVisibility visibility) => Portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = Cast.ArtId, Visibility = visibility }, Ct);

    private Task<ActivityGridView> ReadAsync(TestWorkspace.Member reader, ActivityGridSubject subject) => Grids(reader).GetAsync(new ActivityGridQuery { Subject = subject }, Ct);

    private Task<ActivityGridView> ReadYearAsync(int year) => FreshGrids().GetAsync(new ActivityGridQuery { Subject = Project, Year = year }, Ct);

    private Task<ActivityGridDayView> DayAsync(TestWorkspace.Member reader, ActivityGridSubject subject) => Grids(reader).GetDayAsync(new ActivityGridDayQuery { Subject = subject, Day = MONDAY }, Ct);

    private Task<ActivityGridDayView> ListAsync(DateOnly day) => Grids(Cast.Mona).GetDayAsync(new ActivityGridDayQuery { Subject = Project, Day = day }, Ct);

    private IActivityGridService Grids(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<IActivityGridService>(reader.Browser);

    /// <summary>The grids as Mona reads them in a session of now, since hers ends as the clock moves on.</summary>
    private IActivityGridService FreshGrids() => Cast.Workspace.Server.Api<IActivityGridService>(Cast.Workspace.Server.CreateSessionBrowser(Cast.Mona.Id));

    private async Task<(DateOnly Day, int Total)[]> TotalsAsync(TestWorkspace.Member reader, ActivityGridSubject subject) =>
        (await ReadAsync(reader, subject)).Days.Select(day => (day.Day, day.Total)).ToArray();
}
