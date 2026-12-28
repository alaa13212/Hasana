using Hasana.Application.Goals;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Likes;
using Hasana.Domain.Names;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>What people report of the goals of <see cref="GoalStatusUpdateTestsBase" />.</summary>
public sealed class GoalStatusUpdateTests(PostgresContainer postgres) : GoalStatusUpdateTestsBase(postgres)
{
    private readonly PostgresContainer _postgres = postgres;

    [Fact]
    public async Task An_update_keeps_the_progress_of_its_day_and_the_latest_one_is_the_goals_status()
    {
        await SetValueAsync(50);
        await Updates(Lina).PostAsync(new NewGoalStatusUpdateForm { GoalId = Goal, Value = GoalStatus.OnTrack, Title = " Week one ", CurrentProgress = "**Half** done", NextSteps = "Ship" }, Ct);
        Workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        await SetValueAsync(60);
        long latest = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.AtRisk), "Week two"), Ct);
        await SetValueAsync(150);

        GoalStatusUpdateList list = await Updates(Huda).GetStatusUpdatesAsync(Goal, Ct);
        Assert.Equal((latest, 60m, false, false), (list.Latest!.Summary.Id, list.Latest.Progress!.Current, list.Latest.CanEdit, list.CanPost));
        GoalStatusUpdateSummary earlier = Assert.Single(list.Earlier);
        Assert.Equal(("Week one", GoalStatus.OnTrack, "Lina Haddad", TimeSpan.FromDays(7)), (earlier.Title, earlier.Value, earlier.Author!.Name, list.Latest.Summary.PostedAt - earlier.PostedAt));
        GoalStatusUpdateView opened = await Updates(Huda).GetStatusUpdateAsync(earlier.Id, Ct);
        Assert.Equal(new GoalStanding(new GoalMeasure(GoalMeasureKind.Number, "hours", 0, 200), 50), opened.Progress);
        Assert.Equal((string.Empty, true), (opened.CurrentProgress, opened.CurrentProgressHtml.Contains("<strong>Half</strong>", StringComparison.Ordinal)));
        Assert.Equal((GoalStatus.AtRisk, false), await StandingAsync(Goal));
        GoalSummary listed = Assert.Single((await Goals(Mona).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine }, Ct)).Goals).Goal;
        Assert.Equal((GoalStatus.AtRisk, false), (listed.Status, listed.IsClosed));
    }

    [Fact]
    public async Task The_form_also_sets_the_current_value_of_a_goal_measured_by_hand()
    {
        int line = (await Progress(Mona).GetProgressAsync(Goal, Ct)).Line;
        long id = await Updates(Mona).PostAsync(new NewGoalStatusUpdateForm { GoalId = Goal, Value = GoalStatus.OnTrack, Title = "Week one", Line = line, Number = 80 }, Ct);
        await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack), "Week two"), Ct);

        GoalProgress progress = await Progress(Mona).GetProgressAsync(Goal, Ct);
        Assert.Equal((80m, 80m), (progress.Current, Assert.Single(progress.Values).Amount.Number));
        Assert.Equal(80, (await Updates(Mona).GetStatusUpdateAsync(id, Ct)).Progress!.Current);

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalMeasureChanged,
            () => Updates(Mona).PostAsync(new NewGoalStatusUpdateForm { GoalId = Goal, Value = GoalStatus.OnTrack, Title = "Late", Line = line - 1, Number = 90 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalMeasureChanged,
            () => Updates(Omar).PostAsync(new NewGoalStatusUpdateForm { GoalId = OrganisationGoal, Value = GoalStatus.OnTrack, Title = "Unmeasured", Number = 90 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalNumber,
            () => Updates(Mona).PostAsync(new NewGoalStatusUpdateForm { GoalId = Goal, Value = GoalStatus.OnTrack, Title = "Huge", Line = line, Number = GoalMeasure.MAX_NUMBER + 1 }, Ct));
        Assert.Equal((1, 1), ((await Progress(Mona).GetProgressAsync(Goal, Ct)).Values.Count, (await Updates(Mona).GetStatusUpdatesAsync(Goal, Ct)).Earlier.Count));
    }

    [Fact]
    public async Task Whoever_may_change_the_goal_and_an_Organisation_goals_owner_post_edit_and_delete_any_update()
    {
        long ofTeam = await Updates(Lina).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        long ofOrganisation = await Updates(Workspace.Admin).PostAsync(Reporting((OrganisationGoal, GoalStatus.OnTrack)), Ct);
        Assert.Null((await Updates(Omar).GetStatusUpdateAsync(ofOrganisation, Ct)).Progress);

        foreach ((TestWorkspace.Member other, long goalId, long updateId) in new[] { (Omar, Goal, ofTeam), (Workspace.Admin, Goal, ofTeam), (Huda, OrganisationGoal, ofOrganisation), (Lina, OrganisationGoal, ofOrganisation) })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusUpdateNotAllowed, () => Updates(other).PostAsync(Reporting((goalId, GoalStatus.OnTrack)), Ct));
            GoalStatusUpdateEditForm edit = await EditingAsync(other, (updateId, GoalStatus.OffTrack));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusUpdateNotAllowed, () => Updates(other).EditAsync(edit, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusUpdateNotAllowed, () => Updates(other).DeleteAsync(updateId, Ct));
        }

        DateTimeOffset postedAt = (await Updates(Omar).GetStatusUpdateAsync(ofOrganisation, Ct)).Summary.PostedAt;
        Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await Updates(Omar).EditAsync(await EditingAsync(Omar, (ofOrganisation, GoalStatus.OffTrack)), Ct);
        GoalStatusUpdateSummary edited = (await Updates(Huda).GetStatusUpdateAsync(ofOrganisation, Ct)).Summary;
        Assert.Equal((GoalStatus.OffTrack, true, postedAt, Workspace.Admin.Id), (edited.Value, edited.IsEdited, edited.PostedAt, edited.Author!.Id));

        await Updates(Omar).DeleteAsync(ofOrganisation, Ct);
        await Updates(Mona).DeleteAsync(ofTeam, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(Omar).GetStatusUpdateAsync(ofOrganisation, Ct));
        Assert.Equal((null, false), await StandingAsync(OrganisationGoal));
        Assert.Null((await Updates(Omar).GetStatusUpdatesAsync(OrganisationGoal, Ct)).Latest);
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_marks_nothing_and_one_overtaken_by_another_is_refused()
    {
        long id = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        await Updates(Mona).EditAsync(await EditingAsync(Mona, (id, GoalStatus.OnTrack)), Ct);
        Assert.False((await Updates(Mona).GetStatusUpdateAsync(id, Ct)).Summary.IsEdited);

        GoalStatusUpdateEditForm mine = await EditingAsync(Mona, (id, GoalStatus.AtRisk));
        await Updates(Lina).EditAsync(await EditingAsync(Lina, (id, GoalStatus.OffTrack)), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.StatusUpdateChanged, () => Updates(Mona).EditAsync(mine, Ct));
        Assert.Equal((GoalStatus.OffTrack, false), await StandingAsync(Goal));
    }

    [Fact]
    public async Task An_update_that_makes_no_sense_is_refused()
    {
        (Refusal Refusal, NewGoalStatusUpdateForm Form)[] forms =
        [
            (Refusal.MissingStatusUpdateValue, new NewGoalStatusUpdateForm { GoalId = Goal, Title = "Week one" }),
            (Refusal.UnknownStatusUpdateValue, Reporting((Goal, (GoalStatus)99))),
            (Refusal.MissingStatusUpdateTitle, Reporting((Goal, GoalStatus.OnTrack), " ")),
            (Refusal.StatusUpdateTitleTooLong, Reporting((Goal, GoalStatus.OnTrack), new string('t', DisplayName.MAX_LENGTH + 1))),
            (Refusal.GoalStatusNotOpen, Reporting((Goal, GoalStatus.Achieved))),
            (Refusal.UnknownGoal, Reporting((TestWorkspace.UNKNOWN_ID, GoalStatus.OnTrack))),
        ];
        foreach ((Refusal refusal, NewGoalStatusUpdateForm form) in forms)
            await TestWorkspace.AssertRefusedAsync(refusal, () => Updates(Mona).PostAsync(form, Ct));

        long id = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalStatusNotOpen, async () => await Updates(Mona).EditAsync(await EditingAsync(Mona, (id, GoalStatus.Dropped)), Ct));
    }

    [Fact]
    public async Task An_update_tells_only_the_people_it_newly_mentions()
    {
        long id = await Updates(Lina).PostAsync(new NewGoalStatusUpdateForm { GoalId = Goal, Value = GoalStatus.OnTrack, Title = "Week one", CurrentProgress = $"Ask [Huda](hasana:person/{Huda.Id})" }, Ct);
        GoalStatusUpdateEditForm edit = await EditingAsync(Lina, (id, GoalStatus.OnTrack));
        edit.NextSteps = $"With [Omar](hasana:person/{Omar.Id}) and [Huda](hasana:person/{Huda.Id})";
        await Updates(Lina).EditAsync(edit, Ct);

        foreach (TestWorkspace.Member mentioned in new[] { Huda, Omar })
            Assert.Equal([(NoticeKind.MentionedInGoalStatusUpdate, "Lina Haddad mentioned you in a status update of the goal Grow signups")], await ToldAsync(mentioned));

        Assert.Empty(await ToldAsync(Mona));
        Assert.Empty(await ToldAsync(Lina));
    }

    [Fact]
    public async Task Any_reader_likes_an_update_and_takes_it_back_and_the_goals_page_hears_of_it()
    {
        long id = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        ILikeService likes = Workspace.Server.Api<ILikeService>(Huda.Browser);
        ChangeSignal page = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, Goal), page.SignalAsync);

        await likes.SetLikeAsync(new LikeForm { Kind = LikedKind.GoalStatusUpdate, ItemId = id, IsLiked = true }, Ct);
        await page.WaitAsync();
        LikesView given = (await Updates(Huda).GetStatusUpdatesAsync(Goal, Ct)).Latest!.Likes;
        Assert.Equal((1, true), (given.Count, given.IsLiked));

        await likes.SetLikeAsync(new LikeForm { Kind = LikedKind.GoalStatusUpdate, ItemId = id, IsLiked = false }, Ct);
        Assert.Equal(0, (await Updates(Huda).GetStatusUpdateAsync(id, Ct)).Likes.Count);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => likes.SetLikeAsync(new LikeForm { Kind = LikedKind.GoalStatusUpdate, ItemId = TestWorkspace.UNKNOWN_ID, IsLiked = true }, Ct));
    }

    [Fact]
    public async Task The_updates_of_a_private_goal_are_hidden_from_who_may_not_read_it()
    {
        long id = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.OnTrack)), Ct);
        await Goals(Lina).SetVisibilityAsync(new GoalVisibilityForm { GoalId = Goal, Visibility = Domain.Visibility.ItemVisibility.Private }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Updates(Huda).GetStatusUpdatesAsync(Goal, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Updates(Huda).GetStatusUpdateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate,
            () => Workspace.Server.Api<ILikeService>(Huda.Browser).SetLikeAsync(new LikeForm { Kind = LikedKind.GoalStatusUpdate, ItemId = id, IsLiked = true }, Ct));
    }

    [Fact]
    public async Task Posting_and_deleting_are_kept_in_the_goals_activity_with_the_title_and_heard_by_the_list()
    {
        ChangeSignal list = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(Omar.Browser).WatchAsync(LiveItem.GoalList, list.SignalAsync);
        long id = await Updates(Mona).PostAsync(Reporting((Goal, GoalStatus.AtRisk)), Ct);
        await list.WaitAsync();
        await Updates(Lina).DeleteAsync(id, Ct);
        await list.WaitAsync();

        Assert.Equal([("Lina Haddad", GoalActivityKind.StatusUpdateDeleted, GoalStatus.AtRisk, "Week one"), ("Mona Al-Saud", GoalActivityKind.StatusUpdatePosted, GoalStatus.AtRisk, "Week one")],
            (await Goals(Huda).GetActivityAsync(Goal, Ct)).Take(2).Select(entry => (entry.Actor.Name, entry.Kind, entry.Status!.Value, entry.StatusUpdateTitle!)));
    }

    [Fact]
    public async Task An_agent_posts_no_update_and_closes_no_goal()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(_postgres);
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Sara Nasser", (await workspace.CreateTeamAsync("Studio"), TeamRole.Lead));
        long goal = await workspace.Server.Api<IGoalService>(lead.Browser).CreateGoalAsync(
            new NewGoalForm { Name = "Enter Egypt", Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        foreach (string tool in new[] { "test_post_goal_update", "test_close_goal", "test_reopen_goal" })
        {
            CallToolResult refused = await agent.CallToolAsync(tool, new Dictionary<string, object?> { ["goalId"] = goal }, cancellationToken: Ct);
            Assert.Equal("Refused: GoalChangeNotForAgents.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        }
    }
}
