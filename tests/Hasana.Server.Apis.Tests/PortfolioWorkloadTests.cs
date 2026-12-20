using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Agents;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using ModelContextProtocol.Client;
using Hasana.Server.Apis.Tests.Extensions;

using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A portfolio's Workload on the <see cref="WorkloadCast" />: Lina's Programme portfolio of Art lists the Spring release, and nests Dina's Design work
///     portfolio, which lists the Design team's Campaign.
/// </summary>
public sealed class PortfolioWorkloadTests(PostgresContainer postgres) : WorkloadTestsBase(postgres)
{
    private long _programme;
    private long _designWork;
    private long _campaign;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        _programme = await Portfolios(Cast.Lead).CreatePortfolioAsync(new NewPortfolioForm { Name = "Programme", TeamId = Cast.ArtId }, Ct);
        _designWork = await Portfolios(Cast.Dina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Design work", TeamId = Cast.DesignId }, Ct);
        await Portfolios(Cast.Dina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _designWork, AddedProjectIds = [_campaign] }, Ct);
        await Portfolios(Cast.Lead).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _programme, AddedProjectIds = [Cast.SpringId], AddedPortfolioIds = [_designWork] }, Ct);
    }

    [Fact]
    public async Task Everyone_holding_a_dated_task_in_its_projects_at_any_depth_has_a_row_under_the_team_it_is_assigned_in()
    {
        await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));
        await TaskOfAsync(Cast.Sara, new Work("Rig", Cast.Week.AddDays(2)));
        await TaskOfAsync(Cast.Dina, new Work("Poster", Cast.Week.AddDays(3), Project: _campaign, By: Cast.Dina));
        await TaskOfAsync(Cast.Mona, new Work("Far off", Cast.Week.AddDays(7 * 40)));
        long undated = await Cast.Lead.QuickAddAsync(Cast.SpringId, "Undated");
        await Cast.Lead.AssignAsync(undated, Cast.Lead.Id);
        long closed = await TaskOfAsync(Cast.Lead, new Work("Done", Cast.Week));
        await Cast.Lead.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);

        WorkloadDetail workload = await ReadAsync(Cast.Mona);

        Assert.Equal((WorkloadScope.OfPortfolio(_programme), "Programme"), (workload.Scope, workload.Name));
        Assert.Equal(["Art", "Characters", "Design"], workload.Groups.Select(group => group.TeamName));
        Assert.Equal([["Mona Al-Saud"], ["Sara Al-Noor"], ["Dina Al-Otaibi"]], workload.Groups.Select(group => group.Members.Select(member => member.Person.Name)));
        Assert.All(workload.Groups, group => Assert.Null(group.Intake));
        Assert.Equal(WorkloadQuery.DEFAULT_WEEKS, workload.WeekStarts.Count);
    }

    [Fact]
    public async Task A_deactivated_holder_has_no_row_and_a_guest_keeps_theirs()
    {
        await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));
        await TaskOfAsync(Cast.Sara, new Work("Rig", Cast.Week.AddDays(2)));
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Sara.Id, Ct);
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.ArtId, PersonId = Cast.Mona.Id, Role = TeamRole.Guest }, Ct);

        WorkloadDetail workload = await ReadAsync(Cast.Lead);

        Assert.Equal([(Cast.ArtId, Cast.Mona.Id)], workload.Groups.SelectMany(group => group.Members.Select(member => (group.TeamId, member.Person.Id))));
    }

    [Fact]
    public async Task Someone_holding_work_in_two_teams_has_a_row_under_each_counting_each_task_once()
    {
        await Cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Mona.Id, Role = TeamRole.Member }, Ct);
        await Portfolios(Cast.Dina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _designWork, AddedProjectIds = [Cast.SpringId] }, Ct);
        long sketch = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));
        long poster = await Cast.Dina.QuickAddAsync(_campaign, "Poster");
        await Cast.Dina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = poster, PersonId = Cast.Mona.Id, TeamId = Cast.DesignId }, Ct);
        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(poster, Cast.Week.AddDays(2)), Ct);

        WorkloadDetail workload = await ReadAsync(Cast.Lead);

        WorkloadMember[] rows = workload.Groups.SelectMany(group => group.Members).Where(member => member.Person.Id == Cast.Mona.Id).ToArray();
        Assert.Equal([Cast.ArtId, Cast.DesignId], workload.Groups.Where(group => group.Members.Any(member => member.Person.Id == Cast.Mona.Id)).Select(group => group.TeamId));
        Assert.All(rows, row => Assert.Equal([sketch, poster], row.Tasks.Select(task => task.TaskId!.Value)));
        Assert.All(rows, row => Assert.Equal(2m, row.Weeks[0].InView));
    }

    [Fact]
    public async Task The_Reassign_choices_offer_a_member_of_a_shown_team_who_has_no_row()
    {
        long sketch = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));

        WorkloadDetail workload = await ReadAsync(Cast.Lead);
        WorkloadMoveChoices choices = await Moves(Cast.Lead).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfPortfolio(_programme), TaskId = sketch }, Ct);

        Assert.DoesNotContain(workload.Groups.SelectMany(group => group.Members), member => member.Person.Id == Cast.Lead.Id);
        Assert.Contains(choices.Seats, choice => choice.Seat == new WorkloadSeat(Cast.ArtId, Cast.Lead.Id) && choice.Person.Name == "Lina Al-Harbi");
    }

    [Fact]
    public async Task A_row_counts_all_its_holders_dated_work_with_work_outside_the_portfolio_as_other_and_a_project_listed_twice_once()
    {
        await Portfolios(Cast.Dina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _designWork, AddedProjectIds = [Cast.SpringId] }, Ct);
        long rigs = await Cast.Lead.CreateProjectAsync("Rigs", Cast.ArtId);
        long sketch = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));
        long rig = await TaskOfAsync(Cast.Mona, new Work("Rig", Cast.Week.AddDays(2), Project: rigs));

        WorkloadMember mona = Member(await ReadAsync(Cast.Lead), Cast.Mona);

        Assert.Equal([(sketch, WorkloadTaskKind.InView), (rig, WorkloadTaskKind.Other)], mona.Tasks.Select(task => (task.TaskId!.Value, task.Kind)));
        Assert.Equal((1m, 1m, 2m), (mona.Weeks[0].InView, mona.Weeks[0].Other, mona.Weeks[0].Total));
        Assert.Equal(6m, mona.Capacity);
    }

    [Fact]
    public async Task Work_in_a_project_or_nested_portfolio_the_reader_may_not_read_gives_no_row()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        long hidden = await Portfolios(Cast.Dina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Hidden", TeamId = Cast.DesignId, Visibility = ItemVisibility.Private }, Ct);
        long later = await Cast.Dina.CreateProjectAsync("Later", Cast.DesignId);
        await Portfolios(Cast.Dina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = hidden, AddedProjectIds = [later] }, Ct);
        await Portfolios(Cast.Dina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _designWork, AddedProjectIds = [secret], AddedPortfolioIds = [hidden] }, Ct);
        await TaskOfAsync(Cast.Dina, new Work("Hush", Cast.Week, Project: secret, By: Cast.Dina));
        await TaskOfAsync(Cast.Dina, new Work("Plan", Cast.Week.AddDays(1), Project: later, By: Cast.Dina));

        WorkloadDetail byMona = await ReadAsync(Cast.Mona);
        WorkloadDetail byDina = await ReadAsync(Cast.Dina);

        Assert.Empty(byMona.Groups);
        Assert.Equal(["Hush", "Plan"], Member(byDina, Cast.Dina).Tasks.Select(task => task.Name));
        Assert.All(Member(byDina, Cast.Dina).Tasks, task => Assert.Equal(WorkloadTaskKind.InView, task.Kind));
    }

    [Fact]
    public async Task Only_whoever_may_read_the_portfolio_opens_its_Workload()
    {
        long hidden = await Portfolios(Cast.Dina).CreatePortfolioAsync(new NewPortfolioForm { Name = "Hidden", TeamId = Cast.DesignId, Visibility = ItemVisibility.Private }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Workloads(Cast.Mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfPortfolio(hidden) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Workloads(Cast.Mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfPortfolio(TestWorkspace.UNKNOWN_ID) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio,
            () => Moves(Cast.Mona).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfPortfolio(hidden), TaskId = TestWorkspace.UNKNOWN_ID }, Ct));
        Assert.Equal("Hidden", (await ReadAsync(Cast.Dina, hidden)).Name);
    }

    [Fact]
    public async Task A_move_reassigns_and_moves_dates_as_on_a_team_Workload_and_other_work_stays_put()
    {
        long sketch = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week.AddDays(1)));
        await TaskOfAsync(Cast.Sara, new Work("Rig", Cast.Week.AddDays(2)));
        long rigs = await Cast.Lead.CreateProjectAsync("Rigs", Cast.ArtId);
        long other = await TaskOfAsync(Cast.Mona, new Work("Elsewhere", Cast.Week.AddDays(2), Project: rigs));

        WorkloadMoveChoices choices = await Moves(Cast.Lead).GetChoicesAsync(new WorkloadTaskQuery { Scope = WorkloadScope.OfPortfolio(_programme), TaskId = sketch }, Ct);
        WorkloadMoveResult moved = await Moves(Cast.Lead).MoveAsync(
            new WorkloadMoveForm { Scope = WorkloadScope.OfPortfolio(_programme), TaskId = sketch, Days = 7, Seat = new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id) }, Ct);
        TaskDetail after = await Cast.Lead.Tasks.GetTaskAsync(sketch, Ct);

        Assert.Null(choices.DatesRefusal);
        Assert.Contains(new WorkloadSeat(Cast.CharactersId, Cast.Sara.Id), choices.Seats.Select(choice => choice.Seat));
        Assert.DoesNotContain(choices.Seats, choice => choice.Seat.TeamId == Cast.DesignId);
        Assert.Equal((Cast.Sara.Id, Cast.Week.AddDays(8), false), (after.Assignee!.Id, after.DueDate, moved.IsSuggested));
        Assert.NotNull(moved.Dates.UndoToken);
        await TestWorkspace.AssertRefusedAsync(Refusal.OtherWorkNotMoved,
            () => Moves(Cast.Lead).MoveAsync(new WorkloadMoveForm { Scope = WorkloadScope.OfPortfolio(_programme), TaskId = other, Days = 1 }, Ct));
    }

    [Fact]
    public async Task A_watched_portfolio_Workload_hears_of_work_in_a_nested_portfolio_and_of_its_holders_other_work()
    {
        long poster = await TaskOfAsync(Cast.Dina, new Work("Poster", Cast.Week, Project: _campaign, By: Cast.Dina));
        long outside = await Cast.Dina.CreateProjectAsync("Outside", Cast.DesignId);
        long elsewhere = await TaskOfAsync(Cast.Dina, new Work("Elsewhere", Cast.Week, Project: outside, By: Cast.Dina));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Mona.Browser)
            .WatchAsync(new LiveItem(LiveItemKind.PortfolioWorkload, _programme), signal.SignalAsync);

        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(poster, Cast.Week.AddDays(1)), Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(elsewhere, Cast.Week.AddDays(1)), Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_watched_portfolio_Workload_hears_its_holder_leave_and_not_of_their_other_work_once_they_have()
    {
        await TaskOfAsync(Cast.Sara, new Work("Rig", Cast.Week));
        long outside = await Cast.Lead.CreateProjectAsync("Outside", Cast.ArtId);
        long elsewhere = await TaskOfAsync(Cast.Sara, new Work("Elsewhere", Cast.Week, Project: outside));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Mona.Browser)
            .WatchAsync(new LiveItem(LiveItemKind.PortfolioWorkload, _programme), signal.SignalAsync);

        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Sara.Id, Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Lead.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(elsewhere, Cast.Week.AddDays(1)), Ct);
        await signal.AssertNoneAsync();
    }

    [Fact]
    public async Task An_agent_reads_a_portfolios_Workload()
    {
        await TaskOfAsync(Cast.Dina, new Work("Poster", Cast.Week, Project: _campaign, By: Cast.Dina));
        Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        WorkloadDetail workload = await agent.ReadAsync<WorkloadDetail>("get_workload", new { query = new { scope = new { kind = "Portfolio", id = _programme }, weeks = 1 } });

        Assert.Equal("Programme", workload.Name);
        Assert.Equal("Poster", Member(workload, Cast.Dina).Tasks.Single().Name);
    }

    private static WorkloadMember Member(WorkloadDetail workload, TestWorkspace.Member member) =>
        workload.Groups.SelectMany(group => group.Members).Single(row => row.Person.Id == member.Id);

    private Task<WorkloadDetail> ReadAsync(TestWorkspace.Member member) => ReadAsync(member, _programme);

    private Task<WorkloadDetail> ReadAsync(TestWorkspace.Member member, long portfolioId) =>
        Workloads(member).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfPortfolio(portfolioId) }, Ct);

    private IWorkloadService Workloads(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IWorkloadService>(member.Browser);

    private IWorkloadMoveService Moves(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IWorkloadMoveService>(member.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IPortfolioService>(member.Browser);
}
