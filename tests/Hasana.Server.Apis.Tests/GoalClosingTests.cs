using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the goals of <see cref="GoalStatusUpdateTestsBase" /> close with a result and reopen.</summary>
public sealed class GoalClosingTests(PostgresContainer postgres) : GoalStatusUpdateTestsBase(postgres)
{
    private const int RACES = 5;

    [Theory]
    [InlineData(GoalStatus.Achieved)]
    [InlineData(GoalStatus.PartlyAchieved)]
    [InlineData(GoalStatus.Missed)]
    [InlineData(GoalStatus.Dropped)]
    public async Task Closing_adds_an_update_with_the_result_and_the_progress_which_then_stands_still(GoalStatus result)
    {
        await SetValueAsync(120);

        await CloseAsync(Mona, (Goal, result));

        GoalStatusUpdateList list = await Updates(Mona).GetStatusUpdatesAsync(Goal, Ct);
        Assert.Equal((result, string.Empty, 120m, true, false), (list.Latest!.Summary.Value, list.Latest.Summary.Title, list.Latest.Progress!.Current, list.Latest.IsClosing, list.CanPost));
        Assert.Equal((result, true), await StandingAsync(Goal));
        GoalProgress progress = await Progress(Mona).GetProgressAsync(Goal, Ct);
        Assert.Equal((120m, false), (progress.Current, progress.CanSetValue));
        GoalSummary listed = Assert.Single((await Goals(Mona).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine, IsClosedShown = true }, Ct)).Goals).Goal;
        Assert.Equal((result, true), (listed.Status, listed.IsClosed));
        Assert.Equal([GoalActivityKind.Closed, GoalActivityKind.MeasureChanged], (await ActivityAsync(Goal)).Take(2));
        Assert.Equal(result, (await Goals(Huda).GetActivityAsync(Goal, Ct))[0].Status);
    }

    [Fact]
    public async Task Only_whoever_may_change_the_goal_closes_and_reopens_it()
    {
        foreach ((TestWorkspace.Member other, long goalId) in new[] { (Omar, OrganisationGoal), (Omar, Goal), (Workspace.Admin, Goal) })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => CloseAsync(other, (goalId, GoalStatus.Achieved)));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Updates(other).ReopenAsync(goalId, Ct));
        }

        await CloseAsync(Workspace.Admin, (OrganisationGoal, GoalStatus.Achieved));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Updates(Omar).ReopenAsync(OrganisationGoal, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalClosed, () => CloseAsync(Workspace.Admin, (OrganisationGoal, GoalStatus.Missed)));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusNotClosing, () => CloseAsync(Mona, (Goal, GoalStatus.OnTrack)));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingStatusUpdateValue, () => Updates(Mona).CloseAsync(new GoalClosingForm { GoalId = Goal }, Ct));
        Assert.Equal((GoalStatus.Achieved, true), await StandingAsync(OrganisationGoal));
    }

    [Fact]
    public async Task Reopening_brings_back_the_last_open_status_or_none_and_progress_moves_again()
    {
        await CloseAsync(Workspace.Admin, (OrganisationGoal, GoalStatus.Missed));
        await Updates(Workspace.Admin).ReopenAsync(OrganisationGoal, Ct);
        await Updates(Workspace.Admin).ReopenAsync(OrganisationGoal, Ct);
        Assert.Equal((null, false), await StandingAsync(OrganisationGoal));
        Assert.Equal([GoalActivityKind.Reopened, GoalActivityKind.Closed], (await ActivityAsync(OrganisationGoal)).Take(2));

        await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OffTrack)), Ct);
        await CloseAsync(Mona, (Goal, GoalStatus.PartlyAchieved));
        await Updates(Lina).ReopenAsync(Goal, Ct);

        Assert.Equal((GoalStatus.OffTrack, false), await StandingAsync(Goal));
        await SetValueAsync(30);
        GoalProgress progress = await Progress(Mona).GetProgressAsync(Goal, Ct);
        Assert.Equal((30m, true), (progress.Current, progress.CanSetValue));
        GoalStatusUpdateList list = await Updates(Mona).GetStatusUpdatesAsync(Goal, Ct);
        Assert.Equal((GoalStatus.PartlyAchieved, 0m, false, true), (list.Latest!.Summary.Value, list.Latest.Progress!.Current, list.Latest.IsClosing, list.CanPost));
    }

    [Fact]
    public async Task A_closed_goal_takes_no_update_value_measure_or_connection_but_keeps_its_other_details_open()
    {
        await SetValueAsync(10);
        await SetValueAsync(20);
        GoalProgress seen = await Progress(Mona).GetProgressAsync(Goal, Ct);
        GoalItemForm connection = new() { GoalId = Goal, Kind = GoalItemKind.Goal, ItemId = OrganisationGoal };
        await Connections(Mona).ConnectAsync(connection, Ct);
        await CloseAsync(Mona, (Goal, GoalStatus.Achieved));

        Func<Task>[] locked =
        [
            () => Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct),
            () => SetValueAsync(30),
            () => Progress(Mona).RemoveValueAsync(Goal, seen.Values[1].Id, Ct),
            () => Progress(Mona).SetMeasureAsync(new GoalMeasureForm { GoalId = Goal, Line = seen.Line, Seen = seen.Measure, Kind = GoalMeasureKind.None }, Ct),
            () => Connections(Mona).DisconnectAsync(connection, Ct),
            () => Connections(Mona).ConnectAsync(connection, Ct),
            () => Connections(Mona).SetWeightAsync(new GoalItemWeightForm { GoalId = Goal, Kind = GoalItemKind.Goal, ItemId = OrganisationGoal, Weight = 3 }, Ct),
        ];
        foreach (Func<Task> change in locked)
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalClosed, change);

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusUpdateNotAllowed, () => Updates(Huda).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct));
        await Goals(Mona).RenameAsync(new GoalNameForm { GoalId = Goal, Name = "Grow signups faster" }, Ct);
        await Goals(Mona).SetPeriodAsync(new GoalPeriodForm { GoalId = Goal, Period = GoalPeriod.Between(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1)) }, Ct);
        await Goals(Mona).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = Lina.Id }, Ct);
        await Goals(Mona).AddMemberAsync(new GoalMemberForm { GoalId = Goal, PersonId = Huda.Id }, Ct);
        GoalDetail goal = await Goals(Mona).GetGoalAsync(Goal, Ct);
        Assert.Equal(("Grow signups faster", Lina.Id, false, true), (goal.Name, goal.Owner!.Id, goal.IsOverdue, goal.IsClosed));
        Assert.Equal(20, (await Progress(Mona).GetProgressAsync(Goal, Ct)).Current);
    }

    [Fact]
    public async Task Deleting_the_closing_update_reopens_the_goal()
    {
        await Updates(Omar).PostAsync(Reporting((OrganisationGoal, GoalStatus.AtRisk)), Ct);
        await CloseAsync(Workspace.Admin, (OrganisationGoal, GoalStatus.Achieved));
        long closing = (await Updates(Omar).GetStatusUpdatesAsync(OrganisationGoal, Ct)).Latest!.Summary.Id;

        await Updates(Omar).DeleteAsync(closing, Ct);

        Assert.Equal((GoalStatus.AtRisk, false), await StandingAsync(OrganisationGoal));
        IReadOnlyList<GoalActivityView> activity = await Goals(Huda).GetActivityAsync(OrganisationGoal, Ct);
        Assert.Equal([(GoalActivityKind.Reopened, null), (GoalActivityKind.StatusUpdateDeleted, GoalStatus.Achieved), (GoalActivityKind.Closed, (GoalStatus?)GoalStatus.Achieved)],
            activity.Take(3).Select(entry => (entry.Kind, entry.Status)));
    }

    [Fact]
    public async Task Editing_the_closing_update_gives_it_text_another_result_or_reopens_the_goal()
    {
        await CloseAsync(Mona, (Goal, GoalStatus.Missed));
        long closing = (await Updates(Mona).GetStatusUpdatesAsync(Goal, Ct)).Latest!.Summary.Id;

        GoalStatusUpdateEditForm text = await EditingAsync(Mona, (closing, GoalStatus.PartlyAchieved));
        text.NextSteps = "Try again next year";
        await Updates(Mona).EditAsync(text, Ct);
        Assert.Equal((GoalStatus.PartlyAchieved, true), await StandingAsync(Goal));
        Assert.True((await Updates(Mona).GetStatusUpdateAsync(closing, Ct)).Summary.IsEdited);

        GoalStatusUpdateEditForm opening = await EditingAsync(Mona, (closing, GoalStatus.OnTrack));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingStatusUpdateTitle, () => Updates(Mona).EditAsync(opening, Ct));
        opening.Title = "Not over yet";
        await Updates(Mona).EditAsync(opening, Ct);

        Assert.Equal((GoalStatus.OnTrack, false), await StandingAsync(Goal));
        Assert.Equal(GoalActivityKind.Reopened, (await ActivityAsync(Goal))[0]);
    }

    [Fact]
    public async Task The_owner_is_told_the_result_when_someone_else_closes_or_reopens_the_goal()
    {
        await CloseAsync(Lina, (Goal, GoalStatus.PartlyAchieved));
        await Updates(Lina).ReopenAsync(Goal, Ct);
        await CloseAsync(Mona, (Goal, GoalStatus.Achieved));
        await Updates(Mona).ReopenAsync(Goal, Ct);

        Assert.Equal([(NoticeKind.GoalReopened, "Lina Haddad reopened your goal Grow signups"), (NoticeKind.GoalClosed, "Lina Haddad closed your goal Grow signups as Partly achieved")], await ToldAsync(Mona));

        await Goals(Lina).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = null }, Ct);
        await CloseAsync(Lina, (Goal, GoalStatus.Dropped));
        Assert.Equal(2, (await ToldAsync(Mona)).Count);
        Assert.Empty(await ToldAsync(Lina));
    }

    [Fact]
    public async Task An_edit_that_reopens_the_goal_and_mentions_its_owner_tells_them_once()
    {
        await CloseAsync(Mona, (Goal, GoalStatus.Missed));
        GoalStatusUpdateEditForm edit = await EditingAsync(Lina, ((await Updates(Lina).GetStatusUpdatesAsync(Goal, Ct)).Latest!.Summary.Id, GoalStatus.OnTrack));
        (edit.Title, edit.NextSteps) = ("Not over yet", $"[Mona](hasana:person/{Mona.Id}) and [Huda](hasana:person/{Huda.Id})");

        await Updates(Lina).EditAsync(edit, Ct);

        Assert.Equal(NoticeKind.GoalReopened, Assert.Single(await ToldAsync(Mona)).Kind);
        Assert.Equal(NoticeKind.MentionedInGoalStatusUpdate, Assert.Single(await ToldAsync(Huda)).Kind);
    }

    [Fact]
    public async Task A_value_sent_at_once_with_the_closing_is_in_the_final_figure_or_refused()
    {
        for (int round = 1; round <= RACES; round++)
        {
            int value = round;
            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => CloseAsync(Lina, (Goal, GoalStatus.Achieved))),
                TestWorkspace.OutcomeAsync(() => SetValueAsync(value)));

            Assert.Null(outcomes[0]);
            Assert.Contains(outcomes[1], new Refusal?[] { null, Refusal.GoalClosed });
            GoalProgress progress = await Progress(Mona).GetProgressAsync(Goal, Ct);
            Assert.Equal(progress.Values.LastOrDefault()?.Amount.Number ?? 0, progress.Current);
            Assert.Equal(outcomes[1] is null, progress.Values.Any(set => set.Amount.Number == value));
            await Updates(Lina).ReopenAsync(Goal, Ct);
        }
    }

    [Fact]
    public async Task Of_two_closings_sent_at_once_one_is_refused()
    {
        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => CloseAsync(Lina, (Goal, GoalStatus.Achieved))),
            TestWorkspace.OutcomeAsync(() => CloseAsync(Mona, (Goal, GoalStatus.Missed))));

        Assert.Equal([null, Refusal.GoalClosed], outcomes.Order());
        Assert.Equal((outcomes[0] is null ? GoalStatus.Achieved : GoalStatus.Missed, true), await StandingAsync(Goal));
        Assert.Empty((await Updates(Mona).GetStatusUpdatesAsync(Goal, Ct)).Earlier);
    }

    private IGoalConnectionService Connections(TestWorkspace.Member member) => Workspace.Server.Api<IGoalConnectionService>(member.Browser);
}
