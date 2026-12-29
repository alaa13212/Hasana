using Hasana.Application.Deletion;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Goals;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     What Art's goals take from their sub-goals and projects: Lina leads Art, Mona is a member of it and Omar belongs to no team. Growth is the goal measured, and each
///     test makes what is under it.
/// </summary>
public sealed class GoalAutomaticProgressTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _growth;

    public async ValueTask InitializeAsync() => await SeatAsync(await TestWorkspace.StartAsync(postgres));

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_percentage_goal_averages_its_sub_goals_by_weight_each_between_0_and_100_percent()
    {
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));
        Assert.Null((await ReadAsync(_growth)).Current);
        long past = await MakeSubgoalAsync("Past its target", (Percentage(), 120));
        long behind = await MakeSubgoalAsync("Below its start", (Number("hours", (100, 200)), 50));
        await MakeSubgoalAsync("Halfway down", (Number("SAR", (200, 100)), 150));
        long unmeasured = await MakeGoalAsync("Without a measure");
        await ConnectAsync(_growth, SubGoal(unmeasured));

        Assert.Equal(50, (await ReadAsync(_growth)).Current);
        await WeighAsync((SubGoal(past), 3));
        await WeighAsync((SubGoal(behind), 4));

        GoalProgress progress = await ReadAsync(_growth);
        Assert.Equal((GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), 43.75m), (progress.Measure, progress.Current));
        Assert.Equal([(120m, GoalItemCounting.Counted), (50, GoalItemCounting.Counted), (150, GoalItemCounting.Counted), (null, GoalItemCounting.NoMeasure)],
            (await SubgoalsAsync(_growth)).Select(row => (row.Standing?.Current, row.Counting)));
    }

    [Fact]
    public async Task A_number_goal_adds_up_the_real_values_of_its_sub_goals_with_its_unit_and_shows_the_others()
    {
        long past = await MakeSubgoalAsync("Past its target", (Number("sar", (0, 100)), 250.5m));
        await MakeSubgoalAsync("Below zero", (Number("SAR", (0, 100)), -50));
        await MakeSubgoalAsync("Hours", (Number("hours", (0, 100)), 40));
        await MakeSubgoalAsync("Percent", (Percentage(), 40));
        await WeighAsync((SubGoal(past), 5));

        await MeasureAsync(_growth, Sum("SAR", (0, 400)));

        GoalProgress progress = await ReadAsync(_growth);
        Assert.Equal((200.5m, 50), (progress.Current, progress.Measure.PercentAt(progress.Current!.Value)));
        Assert.Equal([(250.5m, GoalItemCounting.Counted), (-50, GoalItemCounting.Counted), (40, GoalItemCounting.AnotherUnit), (40m, GoalItemCounting.AnotherUnit)],
            (await SubgoalsAsync(_growth)).Select(row => (row.Standing?.Current, row.Counting)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalUnit, () => MeasureAsync(_growth, Sum(" ", (0, 400))));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalTargetIsStart, () => MeasureAsync(_growth, Sum("SAR", (400, 400))));
        Assert.Empty((await ReadAsync(_growth)).Values);
    }

    [Fact]
    public async Task A_goal_from_projects_averages_the_share_of_Milestones_reached_and_what_it_does_not_count_is_related_work()
    {
        long half = await MakeProjectAsync("Half", (Reached: 1, Open: 1));
        long done = await MakeProjectAsync("Done", (Reached: 1, Open: 0));
        long bare = await MakeProjectAsync("Bare", (Reached: 0, Open: 0));
        await _mona.QuickAddAsync(bare, "No Milestone");
        long backlog = await Projects(_lina).CreateProjectAsync(new NewProjectForm { Name = "Backlog", TeamId = _art, Kind = ProjectKind.Backlog }, Ct);
        long portfolio = await _workspace.Server.Api<IPortfolioService>(_lina.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
        long subgoal = await MakeSubgoalAsync("Hours", (Number("hours", (0, 100)), 100));
        foreach (GoalItem item in new[] { Project(half), Project(done), Project(bare), Project(backlog), new GoalItem(GoalItemKind.Portfolio, portfolio) })
            await ConnectAsync(_growth, item);

        await MeasureAsync(_growth, Automatic(GoalMeasureKind.Milestones));
        Assert.Equal(75, (await ReadAsync(_growth)).Current);
        await WeighAsync((Project(half), 2));

        Assert.Equal(66.6667m, (await ReadAsync(_growth)).Current);
        GoalConnections seen = await Connections(_omar).GetConnectionsAsync(_growth, Ct);
        Assert.Equal([
            (half, GoalItemCounting.Counted, (2, 1)), (done, GoalItemCounting.Counted, (1, 1)), (bare, GoalItemCounting.NoMilestones, (0, 0)),
            (backlog, GoalItemCounting.Related, null), (portfolio, GoalItemCounting.Related, ((int, int)?)null),
        ], seen.Work.Select(row => (row.Item.Id, row.Counting, row.Milestones is { } milestones ? (milestones.Count, milestones.ReachedCount) : ((int, int)?)null)));
        Assert.Equal((subgoal, 100, GoalItemCounting.Related), seen.Subgoals.Select(row => (row.Goal.Id, row.Standing!.Current, row.Counting)).Single());
    }

    [Fact]
    public async Task What_was_dropped_stops_counting_and_a_closed_goal_and_a_completed_project_count_as_they_stand()
    {
        long dropped = await MakeProjectAsync("Dropped", (Reached: 1, Open: 0));
        long completed = await MakeProjectAsync("Completed", (Reached: 3, Open: 1));
        long works = await MakeGoalAsync("Works");
        await ConnectAsync(works, Project(dropped));
        await ConnectAsync(works, Project(completed));
        await MeasureAsync(works, Automatic(GoalMeasureKind.Milestones));
        await ReportAsync(dropped, StatusUpdateValue.Dropped);
        await ReportAsync(completed, StatusUpdateValue.Complete);
        await Projects(_lina).SetCompletedAsync(new ProjectCompletionForm { ProjectId = completed, IsCompleted = true }, Ct);
        long abandoned = await MakeSubgoalAsync("Abandoned", (Percentage(), 10));
        long finished = await MakeSubgoalAsync("Finished", (Percentage(), 25));
        await ConnectAsync(_growth, SubGoal(works));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));

        Assert.Equal(75, (await ReadAsync(works)).Current);
        await CloseAsync(abandoned, GoalStatus.Dropped);
        await CloseAsync(finished, GoalStatus.Missed);
        await CloseAsync(works, GoalStatus.Achieved);
        await ReportAsync(dropped, StatusUpdateValue.OnTrack);

        Assert.Equal((50, 75), ((await ReadAsync(_growth)).Current, (await ReadAsync(works)).Current));
        Assert.Equal([GoalItemCounting.Dropped, GoalItemCounting.Counted, GoalItemCounting.Counted], (await SubgoalsAsync(_growth)).Select(row => row.Counting));
        await Updates(_lina).ReopenAsync(works, Ct);
        Assert.Equal(87.5m, (await ReadAsync(works)).Current);
        Assert.Equal(56.25m, (await ReadAsync(_growth)).Current);
    }

    [Fact]
    public async Task A_reopened_project_tells_its_goal_no_status_until_the_next_update()
    {
        long project = await MakeProjectAsync("Reopened", (Reached: 1, Open: 1));
        await ConnectAsync(_growth, Project(project));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.Milestones));
        await ReportAsync(project, StatusUpdateValue.Complete);
        Assert.Equal(StatusUpdateValue.Complete, await ReportedAsync());

        await Projects(_lina).SetCompletedAsync(new ProjectCompletionForm { ProjectId = project, IsCompleted = false }, Ct);
        Assert.Null(await ReportedAsync());

        await ReportAsync(project, StatusUpdateValue.OnTrack);
        Assert.Equal(StatusUpdateValue.OnTrack, await ReportedAsync());

        async Task<StatusUpdateValue?> ReportedAsync() => Assert.Single((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Work).Milestones!.Value.LastReported;
    }

    [Fact]
    public async Task Every_reader_sees_the_same_figure_with_private_items_and_goals_below_counted()
    {
        long open = await MakeSubgoalAsync("Open", (Percentage(), 0));
        long secret = await Goals(_lina).CreateGoalAsync(New("Secret", ItemVisibility.Private), Ct);
        long hiddenProject = await _mona.CreateProjectAsync("Zeppelin", (_art, ItemVisibility.Private));
        await AddMilestoneAsync(hiddenProject, isReached: true);
        await ConnectAsync(secret, Project(hiddenProject));
        await MeasureAsync(secret, Automatic(GoalMeasureKind.Milestones));
        await ConnectAsync(_growth, SubGoal(secret));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));

        foreach (TestWorkspace.Member reader in new[] { _omar, _mona, _workspace.Admin })
            Assert.Equal(50, (await Progress(reader).GetProgressAsync(_growth, Ct)).Current);

        GoalConnections seen = await Connections(_omar).GetConnectionsAsync(_growth, Ct);
        Assert.Equal((open, true), (Assert.Single(seen.Subgoals).Goal.Id, seen.HasHiddenGoals));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.Milestones));
        await ConnectAsync(_growth, Project(hiddenProject));
        Assert.Equal(100, (await Progress(_omar).GetProgressAsync(_growth, Ct)).Current);
        Assert.Empty((await Connections(_omar).GetConnectionsAsync(_growth, Ct)).Work);
    }

    [Fact]
    public async Task A_deleted_project_or_Milestone_stops_counting_and_counts_again_once_restored()
    {
        long done = await MakeProjectAsync("Done", (Reached: 1, Open: 0));
        long half = await MakeProjectAsync("Half", (Reached: 0, Open: 1));
        long reached = await AddMilestoneAsync(half, isReached: true);
        await ConnectAsync(_growth, Project(done));
        await ConnectAsync(_growth, Project(half));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.Milestones));
        Assert.Equal(75, (await ReadAsync(_growth)).Current);

        await Deletions(_lina).DeleteTaskAsync(reached, Ct);
        Assert.Equal(50, (await ReadAsync(_growth)).Current);
        await Deletions(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = reached }, Ct);
        Assert.Equal(75, (await ReadAsync(_growth)).Current);

        await Deletions(_lina).DeleteProjectAsync(half, Ct);
        Assert.Equal(100, (await ReadAsync(_growth)).Current);
        await Deletions(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = half }, Ct);
        Assert.Equal(75, (await ReadAsync(_growth)).Current);
    }

    [Fact]
    public async Task Values_are_not_set_by_hand_and_posting_and_closing_freeze_the_figure()
    {
        long sub = await MakeSubgoalAsync("Sub", (Percentage(), 30));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));
        int line = (await ReadAsync(_growth)).Line;
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalMeasureChanged, () => Progress(_lina).SetValueAsync(new GoalValueForm { GoalId = _growth, Line = line, Number = 5 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalMeasureChanged,
            () => Updates(_lina).PostAsync(new NewGoalStatusUpdateForm { GoalId = _growth, Value = GoalStatus.OnTrack, Title = "Week one", Line = line, Number = 5 }, Ct));

        long posted = await Updates(_lina).PostAsync(new NewGoalStatusUpdateForm { GoalId = _growth, Value = GoalStatus.OnTrack, Title = "Week one" }, Ct);
        await CloseAsync(_growth, GoalStatus.PartlyAchieved);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await SetAsync(sub, 80);

        GoalProgress closed = await ReadAsync(_growth);
        Assert.Equal((30, TimeSpan.FromHours(1)), (closed.Current, _workspace.Server.Clock.GetUtcNow() - closed.CurrentAt));
        Assert.Equal(30, (await Updates(_omar).GetStatusUpdateAsync(posted, Ct)).Progress!.Current);
        await Updates(_lina).ReopenAsync(_growth, Ct);
        Assert.Equal(80, (await ReadAsync(_growth)).Current);
    }

    [Fact]
    public async Task The_daily_job_keeps_one_value_a_day_on_the_line_even_when_two_servers_run_it_at_once()
    {
        await UseAsync(await TestWorkspace.StartAloneAsync(postgres));
        long sub = await MakeSubgoalAsync("Sub", (Percentage(), 30));
        long empty = await MakeGoalAsync("Empty");
        await MeasureAsync(empty, Automatic(GoalMeasureKind.SubgoalAverage));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));

        await Task.WhenAll(KeepAsync(), KeepAsync(), KeepAsync());
        await SetAsync(sub, 60);
        await KeepAsync();

        GoalProgress progress = await ReadAsync(_growth);
        GoalValueRow kept = Assert.Single(progress.Values);
        Assert.Equal((new GoalAmount(GoalMeasureKind.SubgoalAverage, string.Empty, 30), null, 60), (kept.Amount, kept.Person, progress.Current));
        Assert.Empty((await ReadAsync(empty)).Values);
        Assert.Equal([30, 60], (await ReadAsync(sub)).Values.Select(value => value.Amount.Number));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoalValue, () => Progress(_lina).RemoveValueAsync(_growth, kept.Id, Ct));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await KeepAsync();
        Assert.Equal([30, 60], (await ReadAsync(_growth)).Values.Select(value => value.Amount.Number));
        await MeasureAsync(_growth, new GoalMeasureForm { Kind = GoalMeasureKind.None });
        Assert.Equal([60, 30], (await ReadAsync(_growth)).EarlierValues.Select(value => value.Amount.Number));

        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));
        await CloseAsync(_growth, GoalStatus.Achieved);
        await KeepAsync();
        Assert.Empty((await ReadAsync(_growth)).Values);
    }

    [Fact]
    public async Task A_goal_measured_another_way_or_a_new_unit_begins_a_new_line()
    {
        await MeasureAsync(_growth, Number("SAR", (0, 100)));
        await SetAsync(_growth, 40);

        await MeasureAsync(_growth, Sum("SAR", (0, 100)));

        GoalProgress summed = await ReadAsync(_growth);
        Assert.Equal((null, 0, 1), (summed.Current, summed.Values.Count, summed.EarlierValues.Count));
        await Progress(_lina).RemoveValueAsync(_growth, summed.EarlierValues[0].Id, Ct);
        Assert.Empty((await ReadAsync(_growth)).EarlierValues);
    }

    [Fact]
    public async Task A_unit_capitalised_another_way_keeps_the_line_and_its_values()
    {
        await MeasureAsync(_growth, Number("sar", (0, 100)));
        await SetAsync(_growth, 40);
        int line = (await ReadAsync(_growth)).Line;

        await MeasureAsync(_growth, Number("SAR", (0, 100)));

        GoalProgress progress = await ReadAsync(_growth);
        Assert.Equal((line, "SAR", 40m, 1, 0), (progress.Line, progress.Measure.Unit, progress.Current, progress.Values.Count, progress.EarlierValues.Count));
    }

    [Fact]
    public async Task Whatever_moves_the_figure_reaches_the_open_pages_of_every_goal_above()
    {
        long project = await MakeProjectAsync("Launch", (Reached: 0, Open: 0));
        long milestone = await AddMilestoneAsync(project, isReached: false);
        long middle = await MakeGoalAsync("Middle");
        long low = await MakeGoalAsync("Low");
        await ConnectAsync(_growth, SubGoal(middle));
        await ConnectAsync(middle, SubGoal(low));
        await ConnectAsync(low, Project(project));
        ChangeSignal page = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, _growth), page.SignalAsync);

        Func<Task>[] changes =
        [
            () => MeasureAsync(low, Automatic(GoalMeasureKind.Milestones)),
            () => SetStatusAsync(milestone, WorkStatus.Done),
            () => ReportAsync(project, StatusUpdateValue.Dropped),
            () => _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = false }, Ct),
            () => _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct),
            () => Deletions(_lina).DeleteTaskAsync(milestone, Ct),
            () => Deletions(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = milestone }, Ct),
            () => Deletions(_lina).DeleteProjectAsync(project, Ct),
            () => Deletions(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = project }, Ct),
            () => Connections(_lina).DisconnectAsync(new GoalItemForm { GoalId = low, Kind = GoalItemKind.Project, ItemId = project }, Ct),
            () => MeasureAsync(low, Percentage()),
            () => SetAsync(low, 10),
        ];
        foreach (Func<Task> change in changes)
        {
            await page.DrainAsync();
            await change();
            await page.WaitAsync();
        }
    }

    [Fact]
    public async Task A_deep_and_a_wide_tree_are_worked_out_right_with_as_many_queries_as_a_small_one()
    {
        await UseAsync(await _queries.StartWorkspaceAsync(postgres));
        long sub = await MakeSubgoalAsync("Sub", (Percentage(), 10));
        await MeasureAsync(_growth, Automatic(GoalMeasureKind.SubgoalAverage));
        int small = await _queries.OfAsync(() => ReadAsync(_growth));

        long[] deep = await MakeManyAsync(300);
        long[] wide = await MakeManyAsync(300);
        await ConnectDirectlyAsync([(_growth, deep[0]), .. deep.Zip(deep.Skip(1)), .. wide.Select(id => (deep[^1], id)), .. wide.Select(id => (deep[^2], id)), (wide[0], sub)]);

        Assert.Equal(10, (await ReadAsync(_growth)).Current);
        Assert.Equal(small, await _queries.OfAsync(() => ReadAsync(_growth)));
    }

    private async Task SeatAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _growth = await MakeGoalAsync("Growth");
    }

    /// <summary>Puts another workspace in the place of the one the test started with.</summary>
    private async Task UseAsync(TestWorkspace workspace)
    {
        await _workspace.DisposeAsync();
        await SeatAsync(workspace);
    }

    private static GoalItem SubGoal(long id) => new(GoalItemKind.Goal, id);

    private static GoalItem Project(long id) => new(GoalItemKind.Project, id);

    private static GoalMeasureForm Automatic(GoalMeasureKind kind) => new() { Kind = kind };

    private static GoalMeasureForm Percentage() => new() { Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100 };

    private static GoalMeasureForm Number(string unit, (decimal Start, decimal Target) between) => new() { Kind = GoalMeasureKind.Number, Unit = unit, Start = between.Start, Target = between.Target };

    private static GoalMeasureForm Sum(string unit, (decimal Start, decimal Target) between) => new() { Kind = GoalMeasureKind.SubgoalSum, Unit = unit, Start = between.Start, Target = between.Target };

    private static GoalPeriod Period() => new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private Task KeepAsync() => _workspace.Server.RunCheckAsync<DailyGoalValueWorker>();

    private NewGoalForm New(string name, ItemVisibility visibility) => new() { Name = name, TeamId = _art, Visibility = visibility, Period = Period() };

    private Task<long> MakeGoalAsync(string name) => Goals(_lina).CreateGoalAsync(New(name, ItemVisibility.Public), Ct);

    /// <summary>Makes a goal under Growth, measured by hand and at a value.</summary>
    private async Task<long> MakeSubgoalAsync(string name, (GoalMeasureForm Measure, decimal Value) at)
    {
        long goal = await MakeGoalAsync(name);
        await MeasureAsync(goal, at.Measure);
        await SetAsync(goal, at.Value);
        await ConnectAsync(_growth, SubGoal(goal));
        return goal;
    }

    /// <summary>Makes a Delivery project of Art with as many Milestones reached and open.</summary>
    private async Task<long> MakeProjectAsync(string name, (int Reached, int Open) milestones)
    {
        long project = await _mona.CreateProjectAsync(name, _art);
        for (int index = 0; index < milestones.Reached + milestones.Open; index++)
            await AddMilestoneAsync(project, isReached: index < milestones.Reached);

        return project;
    }

    private async Task<long> AddMilestoneAsync(long projectId, bool isReached)
    {
        long task = await _mona.QuickAddAsync(projectId, "Milestone");
        await _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task, IsMilestone = true }, Ct);
        if (isReached)
            await SetStatusAsync(task, WorkStatus.Done);

        return task;
    }

    /// <summary>Puts goals measured as the average of their sub-goals straight in the database.</summary>
    private async Task<long[]> MakeManyAsync(int count)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Goal[] goals = Enumerable.Range(1, count).Select(number => new Goal { Name = $"Goal {number}", TeamId = _art, Period = Period(), CreatedAt = _workspace.Server.Clock.GetUtcNow() }).ToArray();
        foreach (Goal goal in goals)
            goal.MeasureBy(GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), goal.CreatedAt);

        db.Goals.AddRange(goals);
        await db.SaveChangesAsync(Ct);
        return goals.Select(goal => goal.Id).ToArray();
    }

    private async Task ConnectDirectlyAsync(IEnumerable<(long GoalId, long SubgoalId)> links)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        db.GoalConnections.AddRange(links.Select(link => GoalConnection.Of(link.GoalId, SubGoal(link.SubgoalId))));
        await db.SaveChangesAsync(Ct);
    }

    private Task SetStatusAsync(long taskId, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task ReportAsync(long projectId, StatusUpdateValue value) =>
        _workspace.Server.Api<IStatusUpdateService>(_lina.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Value = value, Title = "Week one" }, Ct);

    private Task CloseAsync(long goalId, GoalStatus result) => Updates(_lina).CloseAsync(new GoalClosingForm { GoalId = goalId, Result = result }, Ct);

    private Task ConnectAsync(long goalId, GoalItem item) => Connections(_lina).ConnectAsync(new GoalItemForm { GoalId = goalId, Kind = item.Kind, ItemId = item.Id }, Ct);

    /// <summary>Sets the weight of an item connected to Growth.</summary>
    private Task WeighAsync((GoalItem Item, int Weight) change) =>
        Connections(_lina).SetWeightAsync(new GoalItemWeightForm { GoalId = _growth, Kind = change.Item.Kind, ItemId = change.Item.Id, Weight = change.Weight }, Ct);

    private Task<GoalProgress> ReadAsync(long goalId) => Progress(_omar).GetProgressAsync(goalId, Ct);

    private async Task<IReadOnlyList<ConnectedGoalRow>> SubgoalsAsync(long goalId) => (await Connections(_omar).GetConnectionsAsync(goalId, Ct)).Subgoals;

    private async Task MeasureAsync(long goalId, GoalMeasureForm form)
    {
        GoalProgress seen = await Progress(_lina).GetProgressAsync(goalId, Ct);
        (form.GoalId, form.Line, form.Seen) = (goalId, seen.Line, seen.Measure);
        await Progress(_lina).SetMeasureAsync(form, Ct);
    }

    private async Task SetAsync(long goalId, decimal number) =>
        await Progress(_lina).SetValueAsync(new GoalValueForm { GoalId = goalId, Line = (await ReadAsync(goalId)).Line, Number = number }, Ct);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private IGoalProgressService Progress(TestWorkspace.Member member) => _workspace.Server.Api<IGoalProgressService>(member.Browser);

    private IGoalConnectionService Connections(TestWorkspace.Member member) => _workspace.Server.Api<IGoalConnectionService>(member.Browser);

    private IGoalStatusUpdateService Updates(TestWorkspace.Member member) => _workspace.Server.Api<IGoalStatusUpdateService>(member.Browser);

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(member.Browser);

    private IDeletionService Deletions(TestWorkspace.Member member) => _workspace.Server.Api<IDeletionService>(member.Browser);
}
