using Hasana.Application.AccessRequests;
using Hasana.Application.Deletion;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Deletion;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Goals;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting goals, bringing them back and removing them for good.</summary>
public sealed class GoalDeletionTests(PostgresContainer postgres) : GoalStatusUpdateTestsBase(postgres, hasOwnAdmin: true)
{
    private static readonly GoalPeriod PERIOD = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);

    [Fact]
    public async Task A_teams_goal_is_deleted_by_its_lead_a_lead_above_or_an_admin_and_not_by_others_who_may_change_it()
    {
        TestWorkspace.Member above = await Workspace.AddPersonToAsync("Sara Nasser", (Studio, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await Workspace.AddPersonToAsync("Sami Fahd", (Art, TeamRole.Dispatcher));
        foreach (TestWorkspace.Member other in new[] { Mona, dispatcher, Huda })
        {
            Assert.False((await Goals(other).GetGoalAsync(Goal, Ct)).CanDelete);
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalDeleteNotAllowed, () => DeleteAsync(other, Goal));
        }

        foreach (TestWorkspace.Member member in new[] { Lina, above, Workspace.Admin })
        {
            long goal = await MakeAsync(member.Id.ToString());
            Assert.True((await Goals(member).GetGoalAsync(goal, Ct)).CanDelete);
            await DeleteAsync(member, goal);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(member).GetGoalAsync(goal, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => DeleteAsync(member, goal));
        }
    }

    [Fact]
    public async Task An_Organisation_goal_is_deleted_by_an_admin_or_a_lead_of_a_team_with_none_above()
    {
        TestWorkspace.Member top = await Workspace.AddPersonToAsync("Sara Nasser", (Studio, TeamRole.Lead));
        foreach (TestWorkspace.Member other in new[] { Omar, Lina, Mona })
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalDeleteNotAllowed, () => DeleteAsync(other, OrganisationGoal));

        await DeleteAsync(top, OrganisationGoal);
        await RestoreAsync(OrganisationGoal);
        await DeleteAsync(Workspace.Admin, OrganisationGoal);

        DeletedItem listed = Assert.Single(await Deletions(Workspace.Admin).GetDeletedAsync(Ct));
        Assert.Equal((DeletedKind.Goal, OrganisationGoal, "Enter Egypt", null), (listed.Kind, listed.Id, listed.Name, listed.WithinName));
    }

    [Fact]
    public async Task A_restored_goal_is_as_it_was_and_only_an_admin_restores_it()
    {
        long parent = await MakeAsync("Parent");
        long under = await MakeAsync("Under");
        long project = await Lina.CreateProjectAsync("Spring release", Art);
        await ConnectAsync(parent, SubGoal(Goal));
        await ConnectAsync(Goal, SubGoal(under));
        await ConnectAsync(Goal, new GoalItem(GoalItemKind.Project, project));
        await Goals(Lina).AddMemberAsync(new GoalMemberForm { GoalId = Goal, PersonId = Huda.Id }, Ct);
        await SetValueAsync(50);
        long update = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.AtRisk)), Ct);

        await DeleteAsync(Lina, Goal);

        Assert.DoesNotContain(Goal, await ListedAsync());
        Assert.Empty((await ConnectionsAsync(parent)).Subgoals);
        Assert.Contains(under, await ListedAsync());
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Progress(Lina).GetProgressAsync(Goal, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Updates(Lina).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct));
        await Assert.ThrowsAsync<RefusedException>(() => Updates(Lina).GetStatusUpdateAsync(update, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Deletions(Lina).RestoreAsync(Deleted(Goal), Ct));
        DeletedItem listed = Assert.Single(await Deletions(Workspace.Admin).GetDeletedAsync(Ct));
        Assert.Equal((Goal, "Grow signups", "Art", Lina.Id), (listed.Id, listed.Name, listed.WithinName, listed.DeletedBy.Id));

        await RestoreAsync(Goal);

        GoalDetail back = await Goals(Huda).GetGoalAsync(Goal, Ct);
        Assert.Equal((Mona.Id, GoalStatus.AtRisk), (back.Owner?.Id, back.Status));
        Assert.Contains(back.Members, member => member.Id == Huda.Id);
        Assert.Equal(50, (await Progress(Huda).GetProgressAsync(Goal, Ct)).Current);
        GoalConnections connections = await ConnectionsAsync(Goal);
        Assert.Equal((under, project), (Assert.Single(connections.Subgoals).Goal.Id, Assert.Single(connections.Work).Item.Id));
        Assert.Equal(Goal, Assert.Single((await ConnectionsAsync(parent)).Subgoals).Goal.Id);
        Assert.Equal([GoalActivityKind.Restored, GoalActivityKind.Deleted], (await ActivityAsync(Goal)).Take(2));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => RestoreAsync(Goal));
    }

    [Fact]
    public async Task A_deleted_goal_leaves_the_progress_above_it_and_a_closed_goal_keeps_its_figure()
    {
        long open = await MakeAveragingAsync("Open");
        long closed = await MakeAveragingAsync("Closed");
        long other = await MakeAsync("Other");
        await MeasureAsync(other, new GoalMeasureForm { Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100 });
        await SetValueAsync(100);
        foreach (long above in new[] { open, closed })
        {
            await ConnectAsync(above, SubGoal(Goal));
            await ConnectAsync(above, SubGoal(other));
        }

        await CloseAsync(Lina, (closed, GoalStatus.Achieved));
        Assert.Equal((25, 25), (await CurrentAsync(open), await CurrentAsync(closed)));

        await DeleteAsync(Lina, Goal);
        Assert.Equal((0, 25), (await CurrentAsync(open), await CurrentAsync(closed)));
        await RestoreAsync(Goal);
        Assert.Equal((25, 25), (await CurrentAsync(open), await CurrentAsync(closed)));
    }

    [Fact]
    public async Task The_daily_job_keeps_no_value_of_a_deleted_goal()
    {
        long averaging = await MakeAveragingAsync("Averaging");
        await SetValueAsync(100);
        await ConnectAsync(averaging, SubGoal(Goal));
        await DeleteAsync(Lina, averaging);

        await Workspace.Server.RunCheckAsync<DailyGoalValueWorker>();
        await RestoreAsync(averaging);
        Assert.Empty((await Progress(Lina).GetProgressAsync(averaging, Ct)).Values);

        await Workspace.Server.RunCheckAsync<DailyGoalValueWorker>();
        Assert.Single((await Progress(Lina).GetProgressAsync(averaging, Ct)).Values);
    }

    [Fact]
    public async Task An_open_Access_request_ends_when_its_goal_is_deleted()
    {
        long secret = await Goals(Lina).CreateGoalAsync(New("Runway", ItemVisibility.Private), Ct);
        await ConnectAsync(Goal, SubGoal(secret));
        await Requests(Omar).RequestAsync(new AccessRequestForm { Kind = AccessItemKind.Goal, ItemId = secret }, Ct);
        long request = Assert.Single(await IntakeAsync()).AccessRequest!.Id;

        await DeleteAsync(Lina, secret);

        Assert.Empty(await IntakeAsync());
        Assert.NotNull(await TestWorkspace.OutcomeAsync(() => Requests(Lina).GrantAsync(request, Ct)));
        await RestoreAsync(secret);
        Assert.Equal(AccessRequestState.NoLongerNeeded, Assert.Single(await IntakeAsync()).AccessRequest!.State);
    }

    [Fact]
    public async Task Restoring_drops_the_newer_connection_that_would_close_a_circle_and_says_so_in_Goal_activity()
    {
        long middle = await MakeAsync("Middle");
        long bottom = await MakeAsync("Bottom");
        await ConnectAsync(middle, SubGoal(Goal));
        await ConnectAsync(Goal, SubGoal(bottom));
        await DeleteAsync(Lina, Goal);
        await ConnectAsync(bottom, SubGoal(middle));

        await RestoreAsync(Goal);

        Assert.Equal(Goal, Assert.Single((await ConnectionsAsync(middle)).Subgoals).Goal.Id);
        Assert.Empty((await ConnectionsAsync(Goal)).Subgoals);
        Assert.Equal(middle, Assert.Single((await ConnectionsAsync(bottom)).Subgoals).Goal.Id);
        GoalActivityView dropped = Assert.Single(await Goals(Lina).GetActivityAsync(Goal, Ct), entry => entry.Kind == GoalActivityKind.ItemDisconnected);
        Assert.Equal(("Bottom", ActorKind.Hasana), (dropped.ItemName, dropped.Actor.Kind));
    }

    [Fact]
    public async Task Restoring_drops_the_connection_above_the_goal_when_it_is_the_newer_one()
    {
        long middle = await MakeAsync("Middle");
        long bottom = await MakeAsync("Bottom");
        await ConnectAsync(Goal, SubGoal(bottom));
        await ConnectAsync(middle, SubGoal(Goal));
        await DeleteAsync(Lina, Goal);
        await ConnectAsync(bottom, SubGoal(middle));

        await RestoreAsync(Goal);

        Assert.Empty((await ConnectionsAsync(middle)).Subgoals);
        Assert.Equal(bottom, Assert.Single((await ConnectionsAsync(Goal)).Subgoals).Goal.Id);
        Assert.Equal(middle, Assert.Single((await ConnectionsAsync(bottom)).Subgoals).Goal.Id);
    }

    [Fact]
    public async Task Restoring_a_goal_while_a_circle_is_being_closed_leaves_none()
    {
        long middle = await MakeAsync("Middle");
        long bottom = await MakeAsync("Bottom");
        await ConnectAsync(middle, SubGoal(Goal));
        await ConnectAsync(Goal, SubGoal(bottom));
        await DeleteAsync(Lina, Goal);

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => RestoreAsync(Goal)), TestWorkspace.OutcomeAsync(() => ConnectAsync(bottom, SubGoal(middle))));

        Assert.Null(outcomes[0]);
        int below = (await ConnectionsAsync(Goal)).Subgoals.Count;
        int closing = (await ConnectionsAsync(bottom)).Subgoals.Count;
        Assert.Equal((1, outcomes[1] == Refusal.GoalCycle), (below + closing, below == 1));
    }

    [Fact]
    public async Task Two_people_deleting_a_goal_at_once_delete_it_once_and_tell_its_owner_once()
    {
        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => DeleteAsync(Lina, Goal)), TestWorkspace.OutcomeAsync(() => DeleteAsync(Workspace.Admin, Goal)));

        Assert.Equal([null, Refusal.UnknownGoal], outcomes.Order());
        Assert.Equal(1, await Workspace.ToldAsync(Mona, NoticeKind.GoalDeleted));
    }

    [Fact]
    public async Task A_connection_between_two_deleted_goals_returns_with_the_second_and_one_to_a_goal_gone_for_good_does_not()
    {
        long under = await MakeAsync("Under");
        long gone = await MakeAsync("Gone");
        await ConnectAsync(Goal, SubGoal(under));
        await ConnectAsync(Goal, SubGoal(gone));
        foreach (long goal in new[] { Goal, under, gone })
            await DeleteAsync(Lina, goal);

        await Deletions(Workspace.Admin).PurgeAsync(Deleted(gone), Ct);
        await RestoreAsync(Goal);
        Assert.Empty((await ConnectionsAsync(Goal)).Subgoals);
        await RestoreAsync(under);

        Assert.Equal(under, Assert.Single((await ConnectionsAsync(Goal)).Subgoals).Goal.Id);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => RestoreAsync(gone));
    }

    [Fact]
    public async Task A_circle_through_two_deleted_goals_is_cut_when_the_second_returns()
    {
        long under = await MakeAsync("Under");
        await ConnectAsync(Goal, SubGoal(under));
        await DeleteAsync(Lina, Goal);
        long between = await MakeAsync("Between");
        await ConnectAsync(under, SubGoal(between));
        await DeleteAsync(Lina, under);
        await RestoreAsync(Goal);
        await ConnectAsync(between, SubGoal(Goal));

        await RestoreAsync(under);

        Assert.Equal(under, Assert.Single((await ConnectionsAsync(Goal)).Subgoals).Goal.Id);
        Assert.Empty((await ConnectionsAsync(under)).Subgoals);
        Assert.Equal(Goal, Assert.Single((await ConnectionsAsync(between)).Subgoals).Goal.Id);
    }

    [Fact]
    public async Task Only_the_owner_is_told_in_Activity_and_only_when_someone_else_deletes_the_goal()
    {
        await Goals(Lina).AddMemberAsync(new GoalMemberForm { GoalId = Goal, PersonId = Huda.Id }, Ct);
        await DeleteAsync(Lina, Goal);
        await RestoreAsync(Goal);

        Assert.Equal([(NoticeKind.GoalDeleted, "Lina Haddad deleted your goal Grow signups")], await ToldAsync(Mona));
        foreach (TestWorkspace.Member other in new[] { Lina, Huda, Omar, Workspace.Admin })
            Assert.Equal(0, await Workspace.ToldAsync(other, NoticeKind.GoalDeleted));

        await Goals(Lina).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = Lina.Id }, Ct);
        await DeleteAsync(Lina, Goal);
        await Deletions(Workspace.Admin).PurgeAsync(Deleted(Goal), Ct);

        Assert.Equal(0, await Workspace.ToldAsync(Lina, NoticeKind.GoalDeleted));
        Assert.Equal(1, await Workspace.ToldAsync(Mona, NoticeKind.GoalDeleted));
    }

    [Fact]
    public async Task An_owner_who_leaves_while_the_goal_is_Deleted_does_not_come_back_with_it()
    {
        await DeleteAsync(Lina, Goal);
        await Lina.Teams.RemoveMemberAsync(Art, Mona.Id, Ct);
        await RestoreAsync(Goal);

        Assert.Null((await Goals(Lina).GetGoalAsync(Goal, Ct)).Owner);
    }

    [Fact]
    public async Task A_goal_is_gone_for_good_after_30_days_and_its_sub_goals_stay()
    {
        long under = await MakeAsync("Under");
        await ConnectAsync(Goal, SubGoal(under));
        await SetValueAsync(50);
        await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        await CloseAsync(Mona, (Goal, GoalStatus.Achieved));
        await DeleteAsync(Lina, Goal);

        Workspace.Server.Clock.Advance(TimeSpan.FromDays(DeletionRetention.DAYS) - TimeSpan.FromHours(1));
        await PurgeExpiredAsync();
        Assert.Equal([Goal, under], await StoredAsync(Goal, under));
        Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await PurgeExpiredAsync();

        Assert.Equal([under], await StoredAsync(Goal, under));
    }

    [Fact]
    public async Task Deleting_and_restoring_reach_the_open_pages_of_the_goal_and_of_those_around_it()
    {
        long parent = await MakeAsync("Parent");
        long under = await MakeAsync("Under");
        await ConnectAsync(parent, SubGoal(Goal));
        await ConnectAsync(Goal, SubGoal(under));

        foreach (LiveItem watched in new[] { LiveItem.GoalList, new LiveItem(LiveItemKind.Goal, Goal), new LiveItem(LiveItemKind.Goal, parent), new LiveItem(LiveItemKind.Goal, under) })
        {
            ChangeSignal signal = new();
            await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Omar.Browser).WatchAsync(watched, signal.SignalAsync);
            await DeleteAsync(Lina, Goal);
            await signal.WaitAsync();
            await signal.DrainAsync();
            await RestoreAsync(Goal);
            await signal.WaitAsync();
        }
    }

    private static GoalItem SubGoal(long id) => new(GoalItemKind.Goal, id);

    private static DeletedItemForm Deleted(long goalId) => new() { Kind = DeletedKind.Goal, Id = goalId };

    private NewGoalForm New(string name, ItemVisibility visibility) => new() { Name = name, TeamId = Art, Visibility = visibility, Period = PERIOD };

    /// <summary>Has Lina make a Public goal of Art.</summary>
    private Task<long> MakeAsync(string name) => Goals(Lina).CreateGoalAsync(New(name, ItemVisibility.Public), Ct);

    private async Task<long> MakeAveragingAsync(string name)
    {
        long goal = await MakeAsync(name);
        await MeasureAsync(goal, new GoalMeasureForm { Kind = GoalMeasureKind.SubgoalAverage });
        return goal;
    }

    private async Task MeasureAsync(long goalId, GoalMeasureForm form)
    {
        (form.GoalId, form.Seen) = (goalId, GoalMeasure.NONE);
        await Progress(Lina).SetMeasureAsync(form, Ct);
    }

    private Task ConnectAsync(long goalId, GoalItem item) =>
        Workspace.Server.Api<IGoalConnectionService>(Lina.Browser).ConnectAsync(new GoalItemForm { GoalId = goalId, Kind = item.Kind, ItemId = item.Id }, Ct);

    private Task DeleteAsync(TestWorkspace.Member member, long goalId) => Goals(member).DeleteAsync(goalId, Ct);

    private Task RestoreAsync(long goalId) => Deletions(Workspace.Admin).RestoreAsync(Deleted(goalId), Ct);

    private async Task PurgeExpiredAsync()
    {
        await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);
    }

    /// <summary>The ids of Art's goals as its list shows them.</summary>
    private async Task<IReadOnlyList<long>> ListedAsync() => (await Goals(Lina).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Team, TeamId = Art }, Ct)).Goals.Select(row => row.Goal.Id).ToList();

    /// <summary>Which of the goals with <paramref name="goalIds" /> the database still holds, deleted ones included.</summary>
    private async Task<IReadOnlyList<long>> StoredAsync(params long[] goalIds)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.Goals.IgnoreQueryFilters().Where(goal => goalIds.Contains(goal.Id)).Select(goal => goal.Id).Order().ToListAsync(Ct);
    }

    private async Task<decimal?> CurrentAsync(long goalId) => (await Progress(Lina).GetProgressAsync(goalId, Ct)).Current;

    private Task<GoalConnections> ConnectionsAsync(long goalId) => Workspace.Server.Api<IGoalConnectionService>(Lina.Browser).GetConnectionsAsync(goalId, Ct);

    /// <summary>The Access requests Lina was told of.</summary>
    private Task<IReadOnlyList<InboxItemView>> IntakeAsync() => Workspace.Server.Api<IInboxService>(Lina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct);

    private IDeletionService Deletions(TestWorkspace.Member member) => Workspace.Server.Api<IDeletionService>(member.Browser);

    private IAccessRequestService Requests(TestWorkspace.Member member) => Workspace.Server.Api<IAccessRequestService>(member.Browser);
}
