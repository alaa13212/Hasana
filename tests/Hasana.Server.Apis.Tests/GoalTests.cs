using Hasana.Application.Activity;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Goals of Art, under Studio, and of the Organisation: Sara leads Studio, which has no team above it, Lina leads Art, Mona is a member of Art, Huda is a member of Air
///     and Omar belongs to no team.
/// </summary>
public sealed class GoalTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalPeriod FIRST_QUARTER = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        long air = await _workspace.CreateTeamAsync("Air");
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (air, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_teams_lead_or_a_lead_above_makes_its_goal_and_owns_it_and_others_are_refused()
    {
        long byLead = await Goals(_lina).CreateGoalAsync(New(" Double installs ", _art), Ct);
        long byLeadAbove = await Goals(_sara).CreateGoalAsync(New("Ship weekly", _art), Ct);

        GoalDetail detail = await Goals(_omar).GetGoalAsync(byLead, Ct);
        Assert.Equal(("Double installs", (long?)_art, "Art", (long?)_lina.Id, FIRST_QUARTER), (detail.Name, detail.TeamId, detail.TeamName, detail.Owner?.Id, detail.Period));
        Assert.Equal(_sara.Id, (await Goals(_omar).GetGoalAsync(byLeadAbove, Ct)).Owner?.Id);
        foreach (TestWorkspace.Member other in new[] { _mona, _huda, _omar, _workspace.Admin })
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalCreationNotAllowed, () => Goals(other).CreateGoalAsync(New("Mine", _art), Ct));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingGoalName, () => Goals(_lina).CreateGoalAsync(New(" ", _art), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Goals(_lina).CreateGoalAsync(New("Lost", TestWorkspace.UNKNOWN_ID), Ct));
    }

    [Fact]
    public async Task A_goals_activity_comes_in_pages_of_twenty_that_together_hold_every_entry_once_newest_first()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Name 0", _art), Ct);
        for (int index = 1; index <= 40; index++)
            await Goals(_lina).RenameAsync(new GoalNameForm { GoalId = goal, Name = $"Name {index}" }, Ct);

        ActivityPage<GoalActivityView> first = await Goals(_omar).GetActivityAsync(new ActivityQuery { ItemId = goal }, Ct);
        ActivityPage<GoalActivityView> second = await Goals(_omar).GetActivityAsync(new ActivityQuery { ItemId = goal, Before = ActivityPlace.Of(first.Items[^1]) }, Ct);
        ActivityPage<GoalActivityView> last = await Goals(_omar).GetActivityAsync(new ActivityQuery { ItemId = goal, Before = ActivityPlace.Of(second.Items[^1]) }, Ct);

        Assert.Equal([(20, true), (20, true), (1, false)], new[] { first, second, last }.Select(page => (page.Items.Count, page.HasMore)));
        Assert.Equal([.. Enumerable.Range(1, 40).Reverse().Select(index => $"Name {index}"), null],
            new[] { first, second, last }.SelectMany(page => page.Items).Select(entry => entry.ToName));
    }

    [Fact]
    public async Task A_goal_made_under_another_is_its_sub_goal_and_is_not_made_where_the_one_above_may_not_be_changed()
    {
        long growth = await Goals(_lina).CreateGoalAsync(New("Growth", _art), Ct);
        long whole = await Goals(_sara).CreateGoalAsync(New("Whole", null), Ct);
        Assert.Equal((true, false), ((await Goals(_lina).GetGoalAsync(growth, Ct)).CanAddSubgoals, (await Goals(_omar).GetGoalAsync(growth, Ct)).CanAddSubgoals));

        NewGoalForm form = New("Installs", _art);
        form.ParentId = growth;
        long installs = await Goals(_lina).CreateGoalAsync(form, Ct);

        IGoalConnectionService connections = _workspace.Server.Api<IGoalConnectionService>(_lina.Browser);
        Assert.Equal([installs], (await connections.GetConnectionsAsync(growth, Ct)).Subgoals.Select(row => row.Goal.Id));
        form.ParentId = whole;
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Goals(_lina).CreateGoalAsync(form, Ct));
        Assert.Equal([growth], (await Goals(_lina).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine }, Ct)).Goals.Select(row => row.Goal.Id));
    }

    [Fact]
    public async Task Whoever_works_on_the_teams_projects_changes_its_goal_and_others_are_refused()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);

        foreach (TestWorkspace.Member worker in new[] { _mona, _lina, _sara })
        {
            Assert.True((await Goals(worker).GetGoalAsync(goal, Ct)).CanEdit);
            await Goals(worker).RenameAsync(new GoalNameForm { GoalId = goal, Name = $"By {worker.Id}" }, Ct);
        }

        foreach (TestWorkspace.Member other in new[] { _huda, _omar, _workspace.Admin })
        {
            Assert.False((await Goals(other).GetGoalAsync(goal, Ct)).CanEdit);
            await AssertChangesRefusedAsync(other, goal);
        }
    }

    [Fact]
    public async Task Admins_and_leads_of_a_team_with_none_above_make_and_change_Organisation_goals_and_others_are_refused()
    {
        long byAdmin = await Goals(_workspace.Admin).CreateGoalAsync(New("Enter Egypt", null), Ct);
        long byTopLead = await Goals(_sara).CreateGoalAsync(New("Enter Jordan", null), Ct);

        await Goals(_sara).RenameAsync(new GoalNameForm { GoalId = byAdmin, Name = "Enter Egypt first" }, Ct);
        await Goals(_workspace.Admin).RenameAsync(new GoalNameForm { GoalId = byTopLead, Name = "Enter Jordan next" }, Ct);

        GoalDetail detail = await Goals(_omar).GetGoalAsync(byAdmin, Ct);
        Assert.Equal(("Enter Egypt first", null, null), (detail.Name, detail.TeamId, detail.TeamName));
        Assert.True((await Goals(_sara).GetChoicesAsync(Ct)).CanMakeOrganisationGoals);
        foreach (TestWorkspace.Member other in new[] { _lina, _mona, _omar })
        {
            Assert.False((await Goals(other).GetChoicesAsync(Ct)).CanMakeOrganisationGoals);
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalCreationNotAllowed, () => Goals(other).CreateGoalAsync(New("Mine", null), Ct));
            await AssertChangesRefusedAsync(other, byAdmin);
        }
    }

    [Fact]
    public async Task An_owner_of_an_Organisation_goal_who_is_neither_admin_nor_top_lead_cannot_change_it()
    {
        long goal = await Goals(_sara).CreateGoalAsync(New("Enter Egypt", null), Ct);
        await Goals(_sara).SetOwnerAsync(new GoalOwnerForm { GoalId = goal, PersonId = _mona.Id }, Ct);

        Assert.False((await Goals(_mona).GetGoalAsync(goal, Ct)).CanEdit);
        await AssertChangesRefusedAsync(_mona, goal);
    }

    [Fact]
    public async Task An_agent_makes_changes_and_deletes_no_goal_whatever_its_person_may_do()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Sara Nasser", (await workspace.CreateTeamAsync("Studio"), TeamRole.Lead));
        IGoalService goals = workspace.Server.Api<IGoalService>(lead.Browser);
        long goal = await goals.CreateGoalAsync(New("Enter Egypt", null), Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        CallToolResult made = await agent.CallToolAsync("test_make_goal", new Dictionary<string, object?> { ["name"] = "Its own" }, cancellationToken: Ct);
        CallToolResult renamed = await agent.CallToolAsync("test_rename_goal", new Dictionary<string, object?> { ["goalId"] = goal, ["name"] = "Its own" }, cancellationToken: Ct);
        CallToolResult deleted = await agent.CallToolAsync("test_delete_goal", new Dictionary<string, object?> { ["goalId"] = goal }, cancellationToken: Ct);

        foreach (CallToolResult refused in new[] { made, renamed, deleted })
            Assert.Equal("Refused: GoalChangeNotForAgents.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));

        GoalDetail detail = await goals.GetGoalAsync(goal, Ct);
        Assert.Equal(("Enter Egypt", GoalActivityKind.Made), (detail.Name, Assert.Single(detail.LatestActivity).Kind));
    }

    [Fact]
    public async Task The_lists_hold_the_Organisations_goals_a_teams_and_the_readers_own_the_period_ending_first_leading()
    {
        long later = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Aim high", TeamId = _art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);
        long sooner = await Goals(_lina).CreateGoalAsync(New("Zero defects", _art), Ct);
        long ofOrganisation = await Goals(_sara).CreateGoalAsync(New("Enter Egypt", null), Ct);

        Assert.Equal([sooner, later], (await Goals(_omar).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Team, TeamId = _art }, Ct)).Goals.Select(row => row.Goal.Id));
        Assert.Equal([sooner, later], (await Goals(_lina).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine }, Ct)).Goals.Select(row => row.Goal.Id));
        List<GoalSummary> organisations = (await Goals(_omar).GetGoalsAsync(new GoalsQuery(), Ct)).Goals.Select(row => row.Goal).ToList();
        Assert.Contains(ofOrganisation, organisations.Select(goal => goal.Id));
        Assert.All(organisations, goal => Assert.Null(goal.TeamId));
        Assert.Empty((await Goals(_omar).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Mine }, Ct)).Goals);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Goals(_omar).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Team }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownGoal, () => Goals(_omar).GetGoalAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task An_open_goal_is_overdue_from_the_day_after_its_period_and_can_still_be_changed()
    {
        DateOnly today = (await Goals(_lina).GetChoicesAsync(Ct)).Calendar.Today;
        long endsToday = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Today", TeamId = _art, Period = GoalPeriod.Between(today.AddDays(-9), today) }, Ct);
        long ended = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Yesterday", TeamId = _art, Period = GoalPeriod.Between(today.AddDays(-9), today.AddDays(-1)) }, Ct);

        Assert.Equal((false, true), ((await Goals(_omar).GetGoalAsync(endsToday, Ct)).IsOverdue, (await Goals(_omar).GetGoalAsync(ended, Ct)).IsOverdue));
        Assert.Equal([true, false], (await Goals(_omar).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Team, TeamId = _art }, Ct)).Goals.Select(row => row.Goal.IsOverdue));
        await Goals(_lina).RenameAsync(new GoalNameForm { GoalId = ended, Name = "Still open" }, Ct);
        Assert.Equal("Still open", (await Goals(_lina).GetGoalAsync(ended, Ct)).Name);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_or_fits_no_goal_year_is_refused()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        GoalPeriod[] unfit =
        [
            GoalPeriod.Between(new DateOnly(2027, 2, 2), new DateOnly(2027, 2, 1)),
            new GoalYear(new DateOnly(2027, 4, 1)).PeriodOf(GoalPeriodKind.Quarter, 1),
            FIRST_QUARTER with { Number = 2 },
        ];

        foreach (GoalPeriod period in unfit)
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalPeriod, () => Goals(_lina).SetPeriodAsync(new GoalPeriodForm { GoalId = goal, Period = period }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalPeriod, () => Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Lost", TeamId = _art, Period = period }, Ct));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalPeriod, () => Goals(_lina).SetPeriodAsync(new GoalPeriodForm { GoalId = goal }, Ct));
        Assert.Equal(FIRST_QUARTER, (await Goals(_lina).GetGoalAsync(goal, Ct)).Period);
    }

    [Fact]
    public async Task Changing_the_month_a_goal_year_starts_moves_no_goal_and_new_periods_follow_it()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        IGoalService goals = workspace.Server.Api<IGoalService>(workspace.Admin.Browser);
        IOrganisationSettingsService settings = workspace.Server.Api<IOrganisationSettingsService>(workspace.Admin.Browser);
        long goal = await goals.CreateGoalAsync(New("Enter Egypt", null), Ct);
        Assert.Equal(1, (await goals.GetChoicesAsync(Ct)).Calendar.YearStartMonth);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.GoalYearStartMonth = 4;

        await settings.ChangeAsync(form, Ct);

        GoalDetail detail = await goals.GetGoalAsync(goal, Ct);
        Assert.Equal((FIRST_QUARTER, 4), (detail.Period, detail.Calendar.YearStartMonth));
        await goals.SetPeriodAsync(new GoalPeriodForm { GoalId = goal, Period = FIRST_QUARTER }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalPeriod, () => goals.CreateGoalAsync(New("Enter Jordan", null), Ct));
        GoalPeriod fromApril = new GoalYear(new DateOnly(2026, 4, 1)).PeriodOf(GoalPeriodKind.Quarter, 1);
        await goals.SetPeriodAsync(new GoalPeriodForm { GoalId = goal, Period = fromApril }, Ct);
        Assert.Equal(fromApril, (await goals.GetGoalAsync(goal, Ct)).Period);
        form.GoalYearStartMonth = 13;
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGoalYearStartMonth, () => settings.ChangeAsync(form, Ct));
    }

    [Fact]
    public async Task Goal_activity_says_who_made_and_changed_what_the_latest_ten_first()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        GoalPeriod secondHalf = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Half, 2);
        await Goals(_mona).RenameAsync(new GoalNameForm { GoalId = goal, Name = "Triple installs" }, Ct);
        await Goals(_mona).RenameAsync(new GoalNameForm { GoalId = goal, Name = " Triple installs " }, Ct);
        await Goals(_mona).SetPeriodAsync(new GoalPeriodForm { GoalId = goal, Period = secondHalf }, Ct);
        await Goals(_lina).SetOwnerAsync(new GoalOwnerForm { GoalId = goal, PersonId = _mona.Id }, Ct);
        await Goals(_lina).SetOwnerAsync(new GoalOwnerForm { GoalId = goal }, Ct);

        GoalDetail detail = await Goals(_omar).GetGoalAsync(goal, Ct);

        Assert.Equal([GoalActivityKind.OwnerChanged, GoalActivityKind.OwnerChanged, GoalActivityKind.PeriodChanged, GoalActivityKind.NameChanged, GoalActivityKind.Made],
            detail.LatestActivity.Select(entry => entry.Kind));
        Assert.Equal(["Lina Haddad", "Lina Haddad", "Mona Al-Saud", "Mona Al-Saud", "Lina Haddad"], detail.LatestActivity.Select(entry => entry.Actor.Name));
        Assert.Equal(("Mona Al-Saud", null), (detail.LatestActivity[0].FromOwner?.Name, detail.LatestActivity[0].ToOwner?.Name));
        Assert.Equal(("Lina Haddad", "Mona Al-Saud"), (detail.LatestActivity[1].FromOwner?.Name, detail.LatestActivity[1].ToOwner?.Name));
        Assert.Equal((FIRST_QUARTER, secondHalf), (detail.LatestActivity[2].FromPeriod, detail.LatestActivity[2].ToPeriod));
        Assert.Equal(("Double installs", "Triple installs"), (detail.LatestActivity[3].FromName, detail.LatestActivity[3].ToName));
        Assert.False(detail.HasMoreActivity);

        for (int number = 1; number <= 6; number++)
            await Goals(_mona).RenameAsync(new GoalNameForm { GoalId = goal, Name = $"Name {number}" }, Ct);

        detail = await Goals(_omar).GetGoalAsync(goal, Ct);
        Assert.Equal((10, true, 11), (detail.LatestActivity.Count, detail.HasMoreActivity, (await Goals(_omar).GetActivityAsync(goal, Ct)).Count));
        Assert.Equal("Name 6", detail.LatestActivity[0].ToName);
    }

    [Fact]
    public async Task A_description_keeps_its_text_before_and_after_and_folds_a_quick_second_save()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        await DescribeAsync(_mona, (goal, "One **bold**"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await DescribeAsync(_mona, (goal, "One **bold** two"));

        GoalDetail detail = await Goals(_mona).GetGoalAsync(goal, Ct);
        GoalActivityView folded = Assert.Single(detail.LatestActivity, entry => entry.Kind == GoalActivityKind.DescriptionChanged);
        DescriptionDiff diff = await Goals(_omar).GetDescriptionChangesAsync(goal, folded.RevisionId!.Value, Ct);

        Assert.Equal(("One **bold** two", true), (detail.Description, detail.DescriptionHtml.Contains("<strong>bold</strong>", StringComparison.Ordinal)));
        Assert.Equal("", (await Goals(_omar).GetGoalAsync(goal, Ct)).Description);
        Assert.True(diff.HasChanges());
        long other = await Goals(_lina).CreateGoalAsync(New("Other", _art), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDescriptionChange, () => Goals(_mona).GetDescriptionChangesAsync(other, folded.RevisionId!.Value, Ct));

        await DescribeAsync(_mona, (goal, ""));
        Assert.DoesNotContain(await Goals(_mona).GetActivityAsync(goal, Ct), entry => entry.Kind == GoalActivityKind.DescriptionChanged);
    }

    [Fact]
    public async Task Of_two_descriptions_saved_at_once_one_stands_and_both_are_kept()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        await DescribeAsync(_sara, (goal, "Start"));

        await Task.WhenAll(DescribeAsync(_lina, (goal, "Left")), DescribeAsync(_mona, (goal, "Right")));

        GoalDetail detail = await Goals(_mona).GetGoalAsync(goal, Ct);
        Assert.Contains(detail.Description, new[] { "Left", "Right" });
        Assert.Equal((3, 3), (detail.DescriptionVersion, detail.LatestActivity.Count(entry => entry.Kind == GoalActivityKind.DescriptionChanged)));
    }

    [Fact]
    public async Task Whoever_a_description_newly_mentions_is_told_once_in_Activity()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        string mention = $"Ask [@x](hasana:person/{_omar.Id}) and [@y](hasana:team/{_art})";

        await DescribeAsync(_mona, (goal, mention));
        await DescribeAsync(_mona, (goal, mention + " today"));

        InboxItemView told = Assert.Single(await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.MentionedInGoal, (long?)goal), (told.Kind, told.GoalId));
        Assert.Contains("Double installs", told.Text);
        Assert.Equal(1, await _workspace.ToldAsync(_lina, NoticeKind.MentionedYourTeamInGoal));
    }

    [Fact]
    public async Task The_lists_of_goals_and_a_goals_page_hear_of_a_change()
    {
        ChangeSignal list = new();
        await using IAsyncDisposable listWatch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.GoalList, list.SignalAsync);
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        await list.WaitAsync();
        ChangeSignal page = new();
        await using IAsyncDisposable pageWatch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Goal, goal), page.SignalAsync);

        await DescribeAsync(_mona, (goal, "Twice as many"));

        await page.WaitAsync();
    }

    [Fact]
    public async Task Who_may_not_change_the_goal_is_refused_before_the_text_is_read()
    {
        long goal = await Goals(_lina).CreateGoalAsync(New("Double installs", _art), Ct);
        GoalDescriptionForm form = new() { GoalId = goal, Description = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1) };

        await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, () => Goals(_omar).DescribeAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionTooLong, () => Goals(_lina).DescribeAsync(form, Ct));
    }

    /// <summary>Saves a description over the one the goal has now.</summary>
    private Task DescribeAsync(TestWorkspace.Member member, (long GoalId, string Text) description) =>
        Goals(member).DescribeAsync(new GoalDescriptionForm
        {
            GoalId = description.GoalId,
            Description = description.Text,
            IsLeaving = true,
        }, Ct);

    /// <summary>Fails unless every kind of change <paramref name="member" /> tries on the goal is refused.</summary>
    private async Task AssertChangesRefusedAsync(TestWorkspace.Member member, long goal)
    {
        IGoalService goals = Goals(member);
        Func<Task>[] changes =
        [
            () => goals.RenameAsync(new GoalNameForm { GoalId = goal, Name = "Taken" }, Ct),
            () => goals.DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = "Taken" }, Ct),
            () => goals.SetOwnerAsync(new GoalOwnerForm { GoalId = goal }, Ct),
            () => goals.SetPeriodAsync(new GoalPeriodForm { GoalId = goal, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2)) }, Ct),
            () => goals.GetOwnerCandidatesAsync(goal, Ct),
        ];
        foreach (Func<Task> change in changes)
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalChangeNotAllowed, change);
    }

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);

    private static NewGoalForm New(string name, long? teamId) => new() { Name = name, TeamId = teamId, Period = FIRST_QUARTER };
}
