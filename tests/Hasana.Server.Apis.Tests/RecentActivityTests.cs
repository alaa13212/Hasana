using Hasana.Application.Goals;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Recent activity Widget tells of. Mona works in Art, whose Spring release is hers and was made on the first day.</summary>
public sealed class RecentActivityTests(PostgresContainer postgres) : ArtTeamWorkTestsBase(postgres)
{
    [Fact]
    public async Task Work_on_tasks_and_projects_comes_newest_first_with_who_did_what()
    {
        await CompleteAsync(await OwnAsync("Sketch the hero"));
        long milestone = await OwnAsync("Launch");
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await DueAsync(milestone, MONDAY.AddDays(3));
        Tick();
        await DueAsync(milestone, MONDAY.AddDays(5));
        Tick();
        await CompleteAsync(milestone);
        Tick();
        await FinishOnAsync(MONDAY.AddDays(20));
        await FinishOnAsync(MONDAY.AddDays(30));
        Tick();
        await PostAsync(StatusUpdateValue.Complete);
        Tick();
        await Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId, IsCompleted = false }, Ct);

        IReadOnlyList<RecentActivityItem> items = (await ReadAsync(Cast.Omar, Cast.ArtId)).Items;

        Assert.Equal(
        [
            RecentActivityKind.ProjectReopened, RecentActivityKind.StatusUpdatePosted, RecentActivityKind.ProjectCompleted, RecentActivityKind.TargetFinishMoved, RecentActivityKind.MilestoneReached,
            RecentActivityKind.MilestoneMoved, RecentActivityKind.TaskCompleted, RecentActivityKind.ProjectCreated,
        ], items.Select(item => item.Kind));
        Assert.All(items, item => Assert.Equal((Cast.Mona.Id, 1), (item.Actor.Id, item.Count)));
        Assert.Equal(("Spring release", "Week 1", StatusUpdateValue.Complete, ProjectLink.OverviewPathOf(Cast.ProjectId)), (items[1].Name, items[1].UpdateTitle, items[1].Status, items[1].Path));
        Assert.Equal((MONDAY.AddDays(20), MONDAY.AddDays(30)), (items[3].From, items[3].To));
        Assert.Equal(("Launch", milestone, MONDAY.AddDays(3), MONDAY.AddDays(5)), (items[5].Name, items[5].TaskId, items[5].From, items[5].To));
        Assert.Equal(("Sketch the hero", "Spring release", null), (items[6].Name, items[6].ProjectName, items[6].Path));
    }

    [Fact]
    public async Task A_date_one_Actor_moves_several_times_in_a_day_is_told_from_where_it_began_and_not_at_all_when_it_ends_there()
    {
        long milestone = await OwnAsync("Launch");
        await Cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await MoveBothAsync(3);
        Cast.MoveTo(MONDAY.AddDays(1));
        foreach (int day in new[] { 5, 8, 9 })
            await MoveBothAsync(day);
        Cast.MoveTo(MONDAY.AddDays(2));
        foreach (int day in new[] { 12, 9 })
            await MoveBothAsync(day);

        RecentActivityItem[] moves = (await ReadAsync(Cast.Mona)).Items.Where(item => item.To is not null).OrderBy(item => item.Kind).ToArray();

        Assert.Equal(
            [(RecentActivityKind.MilestoneMoved, MONDAY.AddDays(3), MONDAY.AddDays(9), 1), (RecentActivityKind.TargetFinishMoved, MONDAY.AddDays(3), MONDAY.AddDays(9), 1)],
            moves.Select(item => (item.Kind, item.From!.Value, item.To!.Value, item.Count)));

        async Task MoveBothAsync(int day)
        {
            await DueAsync(milestone, MONDAY.AddDays(day));
            await FinishOnAsync(MONDAY.AddDays(day));
            Tick();
        }
    }

    [Fact]
    public async Task The_goals_of_the_teams_are_told_of_and_an_Organisation_goal_is_not()
    {
        IGoalService goals = Cast.Workspace.Server.Api<IGoalService>(Cast.Sami.Browser);
        IGoalStatusUpdateService updates = Cast.Workspace.Server.Api<IGoalStatusUpdateService>(Cast.Sami.Browser);
        GoalPeriod period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = "Grow signups", TeamId = Cast.ArtId, Period = period }, Ct);
        await Cast.Workspace.Server.Api<IGoalService>(Cast.Workspace.Admin.Browser).CreateGoalAsync(new NewGoalForm { Name = "Enter Egypt", Period = period }, Ct);
        Tick();
        await updates.PostAsync(new NewGoalStatusUpdateForm { GoalId = goal, Value = GoalStatus.AtRisk, Title = "Week one" }, Ct);
        Tick();
        await updates.CloseAsync(new GoalClosingForm { GoalId = goal, Result = GoalStatus.Achieved }, Ct);

        RecentActivityItem[] told = (await ReadAsync(Cast.Mona)).Items.Where(item => item.Path == GoalLink.PathOf(goal)).ToArray();

        Assert.Equal(
            [(RecentActivityKind.GoalClosed, GoalStatus.Achieved), (RecentActivityKind.GoalUpdated, GoalStatus.AtRisk), (RecentActivityKind.GoalCreated, null)],
            told.Select(item => (item.Kind, item.GoalStatus)));
        Assert.DoesNotContain((await ReadAsync(Cast.Mona)).Items, item => item.Name == "Enter Egypt");
    }

    [Fact]
    public async Task What_the_reader_may_not_read_is_left_out_without_a_word_and_a_completion_taken_back_the_same_day_too()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret deal", (Cast.ArtId, ItemVisibility.Private));
        await CompleteAsync(await Cast.Mona.QuickAddOwnAsync(secret, "Close the deal"));
        long undone = await OwnAsync("Sketch the hero");
        await CompleteAsync(undone);
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = undone, Status = WorkStatus.ToDo }, Ct);

        Assert.Equal([RecentActivityKind.ProjectCreated], (await ReadAsync(Cast.Omar, Cast.ArtId)).Items.Select(item => item.Kind));
        Assert.Equal((false, 0, false), await OutcomeAsync(Cast.Omar));
        Assert.Contains((await ReadAsync(Cast.Mona)).Items, item => item is { Name: "Close the deal", ProjectName: "Secret deal" });
    }

    [Fact]
    public async Task Repeats_by_one_Actor_on_one_day_in_one_project_fold_and_open_in_place()
    {
        long other = await Cast.Mona.CreateProjectAsync("Autumn release", Cast.ArtId);
        await CompleteAsync(await OwnAsync("One"));
        Tick();
        await CompleteAsync(await OwnAsync("Two"));
        Tick();
        await CompleteAsync(await Cast.Mona.QuickAddOwnAsync(other, "Elsewhere"));
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        long byAgent = await OwnAsync("By the agent");
        Tick();
        await agent.CallOkAsync("set_completed", new { taskId = byAgent, isCompleted = true });
        Cast.MoveTo(MONDAY.AddDays(1));
        await CompleteAsync(await OwnAsync("Next day"));

        RecentActivityItem[] completed = (await ReadAsync(Cast.Mona)).Items.Where(item => item.Kind == RecentActivityKind.TaskCompleted).ToArray();

        Assert.Equal([("Next day", 1, ActorKind.Person), ("By the agent", 1, ActorKind.Agent), ("Elsewhere", 1, ActorKind.Person), ("Two", 2, ActorKind.Person)],
            completed.Select(item => (item.Name, item.Count, item.Actor.Kind)));
        Assert.Equal(["Two", "One"], (await RepeatsAsync(completed[3])).Select(item => item.Name));
        Assert.Empty(await RepeatsAsync(completed[3] with { EntryId = TestWorkspace.UNKNOWN_ID }));
    }

    [Fact]
    public async Task What_a_Rule_did_is_the_Rules()
    {
        RuleCast rules = new(Cast);
        await rules.MakeAsync(("On moved", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.Done));
        long task = await OwnAsync("By the rule");
        await rules.MoveAsync(task, await rules.AddSectionAsync("Finished"));
        await rules.RunAsync();

        ActorSummary actor = (await ReadAsync(Cast.Mona)).Items.Single(item => item.Kind == RecentActivityKind.TaskCompleted).Actor;

        Assert.Equal((ActorKind.Rule, "On moved"), (actor.Kind, actor.Name));
    }

    [Fact]
    public async Task It_starts_with_ten_lines_lists_more_when_asked_and_goes_back_30_days()
    {
        await CompleteAsync(await OwnAsync("On the first day"));
        for (int day = 1; day <= 10; day++)
        {
            Cast.MoveTo(MONDAY.AddDays(day));
            await CompleteAsync(await OwnAsync($"Day {day}"));
        }

        RecentActivity first = await ReadAsync(Cast.Mona);
        RecentActivity more = await Service(Cast.Mona).GetAsync(new RecentActivityQuery { Count = 20 }, Ct);
        Assert.Equal((10, true, "Day 10"), (first.Items.Count, first.HasMore, first.Items[0].Name));
        Assert.Equal((12, false, RecentActivityKind.ProjectCreated), (more.Items.Count, more.HasMore, more.Items[^1].Kind));

        Cast.MoveTo(MONDAY.AddDays(RecentActivity.DAYS - 1));
        Assert.Equal("On the first day", (await Service(Cast.Mona).GetAsync(new RecentActivityQuery { Count = 20 }, Ct)).Items[^1].Name);
        Cast.MoveTo(MONDAY.AddDays(RecentActivity.DAYS));
        Assert.Equal("Day 1", (await Service(Cast.Mona).GetAsync(new RecentActivityQuery { Count = 20 }, Ct)).Items[^1].Name);
    }

    private void Tick() => Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

    private Task<long> OwnAsync(string name) => Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, name);

    private Task CompleteAsync(long taskId) => Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done }, Ct);

    private Task DueAsync(long taskId, DateOnly date) => Cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, date), Ct);

    private Task FinishOnAsync(DateOnly date) => Cast.Mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = Cast.ProjectId, TargetFinish = new DateUpdate(date) }, Ct);

    private Task PostAsync(StatusUpdateValue value) =>
        Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = value, Title = "Week 1" }, Ct);

    private Task<RecentActivity> ReadAsync(TestWorkspace.Member reader, params long[] teamIds) =>
        Service(reader).GetAsync(new RecentActivityQuery { TeamIds = teamIds.Length == 0 ? null : [.. teamIds] }, Ct);

    private async Task<(bool HasTeams, int Count, bool HasMore)> OutcomeAsync(TestWorkspace.Member reader)
    {
        RecentActivity read = await ReadAsync(reader);
        return (read.HasTeams, read.Items.Count, read.HasMore);
    }

    private Task<IReadOnlyList<RecentActivityItem>> RepeatsAsync(RecentActivityItem item) => Service(Cast.Mona).GetRepeatsAsync(new ActivityRepeatsQuery { Kind = item.Kind, EntryId = item.EntryId }, Ct);

    /// <summary>The service as <paramref name="reader" /> calls it in a session begun now.</summary>
    private IRecentActivityService Service(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<IRecentActivityService>(Cast.Workspace.Server.CreateSessionBrowser(reader.Id));
}
