using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class GoalListScreenTests : LocalisedContextBase
{
    private const string LAST_LIST = "hasana.goal-list";
    private const string FILTER = "goals-filter";
    private const long PARENT = 12;
    private const long CHILD = 34;
    private const long GRANDCHILD = 56;

    private static readonly GoalStanding HALF = new(new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 0, 100), 50);
    private static readonly GoalSummary RENDERS = DefaultServerAnswers.GOALS[1];

    /// <summary>A goal on track with a sub-goal at risk, which has a sub-goal without a status.</summary>
    private static readonly GoalList TOP_ONLY = new(
        [new GoalListRow(DefaultServerAnswers.GOALS[0] with { Id = PARENT, Status = GoalStatus.OnTrack, IsOverdue = false }, HALF, 2, 1)],
        [],
        [DefaultServerAnswers.GOALS[0].Period, RENDERS.Period],
        [DefaultServerAnswers.HUDA]);

    private static readonly GoalList UNFOLDED = TOP_ONLY with
    {
        Opened =
        [
            new OpenedGoal(PARENT, [new GoalListRow(RENDERS with { Id = CHILD, Status = GoalStatus.AtRisk }, null, 1, 1)]),
            new OpenedGoal(CHILD, [new GoalListRow(RENDERS with { Id = GRANDCHILD, Name = "Buy a farm" }, null, 0, 0)]),
        ],
    };

    private readonly StubBrowserStorage _storage = new();
    private readonly StubBrowserDocument _document = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public GoalListScreenTests()
    {
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserDocument>(_document);
    }

    [Theory]
    [InlineData(null, "/goals/organisation")]
    [InlineData("/goals/organisation", "/goals/organisation")]
    [InlineData("/goals/mine", "/goals/mine")]
    [InlineData("/goals/teams/3", "/goals/teams/3")]
    [InlineData("/goals/teams/9999", "/goals/organisation")]
    [InlineData("/settings", "/goals/organisation")]
    public void The_page_opens_on_the_list_last_used_and_on_the_Organisations_when_it_can_no_longer_be_opened(string? last, string opened)
    {
        if (last is not null)
            _storage.Values[LAST_LIST] = last.Replace("/3", $"/{DefaultServerAnswers.ART}", StringComparison.Ordinal);

        Render<GoalsPage>();

        Assert.EndsWith(opened.Replace("/3", $"/{DefaultServerAnswers.ART}", StringComparison.Ordinal), Navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(Sent());
    }

    [Fact]
    public void A_list_a_link_names_opens_and_is_kept_as_the_one_last_used()
    {
        _storage.Values[LAST_LIST] = GoalLink.MINE;

        Render<GoalsPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.ART));

        Assert.Equal((GoalScope.Team, (long?)DefaultServerAnswers.ART), (Assert.Single(Sent()).Scope, Sent()[0].TeamId));
        Assert.Equal(GoalLink.TeamPathOf(DefaultServerAnswers.ART), _storage.Values[LAST_LIST]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Goals_opened_again_offer_the_dialog_that_makes_one_before_the_server_answers_and_keep_what_is_picked_there(bool canMakeOrganisationGoals)
    {
        GoalChoices choices = new(canMakeOrganisationGoals, DefaultServerAnswers.GOAL_CALENDAR);
        Server.Answer<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default), choices);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead)));
        Show().WaitForElement("#create-goal-open");
        TaskCompletionSource<GoalChoices> reading = Server.Hold<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default));

        IRenderedComponent<GoalsPage> page = Show();

        Assert.NotEmpty(page.FindAll("#create-goal-open"));
        page.Pick("goal-team", canMakeOrganisationGoals ? 3 : 2);
        reading.SetResult(choices);
        page.WaitForElement("#goals");
        page.Find("#goal-name").Change("Grow");
        page.Find("#create-goal-form").Submit();
        NewGoalForm sent = Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.ENGINEERING, sent.TeamId);
    }

    [Fact]
    public async Task Leaving_Goals_while_it_finds_its_list_does_not_bring_the_reader_back()
    {
        TaskCompletionSource<string?> last = new();
        _storage.Held[LAST_LIST] = last.Task;
        IRenderedComponent<GoalsPage> page = Render<GoalsPage>();
        Navigation.NavigateTo(ProjectLink.ROOT);

        await page.InvokeAsync(() => page.Instance.DisposeAsync().AsTask());
        await page.InvokeAsync(() => last.SetResult(GoalLink.ORGANISATION));

        Assert.EndsWith(ProjectLink.ROOT, Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_picked_while_Goals_finds_its_own_stays_open()
    {
        TaskCompletionSource<string?> last = new();
        _storage.Held[LAST_LIST] = last.Task;
        IRenderedComponent<GoalsPage> page = Render<GoalsPage>();
        Navigation.NavigateTo(GoalLink.MINE);

        page.Render(parameters => parameters.Add(goals => goals.List, "mine"));
        await page.InvokeAsync(() => last.SetResult(GoalLink.ORGANISATION));

        page.WaitForAssertion(() => Assert.Contains(Sent(), query => query.Scope == GoalScope.Mine));
        Assert.EndsWith(GoalLink.MINE, Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Name,Status,Goal owner,Goal period,Progress", "On track", "2 sub-goals")]
    [InlineData("ar", "الاسم,الحالة,مالك الهدف,فترة الهدف,التقدم", "على المسار", "هدفان فرعيان")]
    public void The_table_tells_the_status_owner_period_and_progress_and_a_card_the_number_of_sub_goals(string code, string heads, string status, string subgoals)
    {
        UseLanguage(code);
        Answer(TOP_ONLY);

        IRenderedComponent<GoalsPage> page = Show();

        Assert.Equal(heads.Split(','), page.FindAll(".goal-list .item-table-head > span").Select(head => head.TextContent));
        IElement row = page.Find($"#goal-{PARENT}");
        Assert.Equal(status, row.QuerySelector(".goal-status")!.TextContent.Trim());
        Assert.Equal(DefaultServerAnswers.HUDA.Name, row.QuerySelector(".goal-owner")!.TextContent.Trim());
        Assert.NotNull(row.QuerySelector(".goal-item-progress .goal-standing-facts"));
        Assert.Equal(subgoals, row.QuerySelector(".goal-subgoals.is-card-only")!.TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Show the sub-goals of", "No status")]
    [InlineData("ar", "إظهار الأهداف الفرعية للهدف", "بلا حالة")]
    public void Sub_goals_show_under_their_goal_at_once_and_stay_folded_in_the_browser_without_another_read(string code, string label, string none)
    {
        UseLanguage(code);
        Answer(UNFOLDED);

        IRenderedComponent<GoalsPage> page = Show();

        Assert.True(Assert.Single(Sent()).IsUnfolded);
        Assert.Equal([$"goal-{PARENT}", $"goal-{PARENT}-{CHILD}", $"goal-{PARENT}-{CHILD}-{GRANDCHILD}"], RowsOf(page));
        Assert.Equal(["--depth: 0", "--depth: 1", "--depth: 2"], page.FindAll("#goals .goal-fold").Select(cell => cell.GetAttribute("style")));
        Assert.Equal(none, page.Find($"#goal-{PARENT}-{CHILD}-{GRANDCHILD} .goal-status").TextContent.Trim());
        IElement fold = page.Find($"#goal-fold-{PARENT}");
        Assert.Equal("true", fold.GetAttribute("aria-expanded"));
        Assert.StartsWith(label, fold.GetAttribute("aria-label"), StringComparison.Ordinal);

        fold.Click();

        Assert.Equal([$"goal-{PARENT}"], RowsOf(page));
        Assert.Single(Sent());
        Assert.Equal([$"goal-{PARENT}"], RowsOf(Show()));
        page.Find($"#goal-fold-{PARENT}").Click();
        Assert.Equal(3, RowsOf(page).Count);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_goal_whose_sub_goals_the_list_had_no_room_for_is_asked_for_with_those_above_it_when_it_is_opened()
    {
        Answer(UNFOLDED with { Opened = [UNFOLDED.Opened[0]] });
        IRenderedComponent<GoalsPage> page = Show();
        Assert.Equal("false", page.Find($"#goal-fold-{PARENT}-{CHILD}").GetAttribute("aria-expanded"));
        Answer(UNFOLDED);

        page.Find($"#goal-fold-{PARENT}-{CHILD}").Click();

        Assert.Equal([PARENT, CHILD], Sent()[^1].OpenedIds);
        Assert.Equal(3, RowsOf(page).Count);
    }

    [Theory]
    [InlineData("en", "Q3 2026,2026,Q4 2026,2027", "No status,On track,At risk,Off track,Overdue,Achieved,Partly achieved,Missed,Dropped", "No owner", "This quarter,This year,Show closed")]
    [InlineData("ar", "الربع الثالث 2026,2026,الربع الرابع 2026,2027", "بلا حالة,على المسار,معرّض للخطر,خارج المسار,انتهت فترته,تحقق,تحقق جزئيًا,لم يتحقق,متروك", "بلا مالك", null)]
    public void The_filter_offers_the_periods_statuses_and_owners_of_the_list(string code, string periods, string statuses, string noOwner, string? quick)
    {
        UseLanguage(code);
        Answer(TOP_ONLY);
        IRenderedComponent<GoalsPage> page = Show();

        Assert.Equal(periods.Split(',').Order(), page.OpenFilter($"{FILTER}-period").Order());
        Assert.Equal(statuses.Split(','), page.OpenFilter($"{FILTER}-status"));
        Assert.Equal([noOwner, DefaultServerAnswers.HUDA.Name], page.OpenFilter($"{FILTER}-owner"));
        if (quick is not null)
            Assert.Equal(quick.Split(','), page.FindAll(".quick-filter").Select(button => button.TextContent));

        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "On track", "Overdue", "Status: On track, Overdue")]
    [InlineData("ar", "على المسار", "انتهت فترته", "الحالة: على المسار، انتهت فترته")]
    public void Several_values_narrow_the_list_at_once_stay_in_the_address_and_show_as_chips(string code, string onTrack, string overdue, string chip)
    {
        UseLanguage(code);
        Answer(TOP_ONLY);
        IRenderedComponent<GoalsPage> page = Show();
        GoalsQuery opened = Assert.Single(Sent());
        Assert.Equal((0, 0, 0, false), (opened.Periods.Count, opened.Statuses.Count, opened.OwnerIds.Count, opened.IsClosedShown));

        page.PickFilter($"{FILTER}-status", onTrack);
        page.PickFilter($"{FILTER}-status", overdue);
        page.PickFilter($"{FILTER}-owner", DefaultServerAnswers.HUDA.Name);

        GoalsQuery asked = Sent()[^1];
        Assert.Equal([GoalStatusFilter.OnTrack, GoalStatusFilter.Overdue], asked.Statuses);
        Assert.Equal([DefaultServerAnswers.HUDA.Id], asked.OwnerIds);
        Assert.Contains("status=OnTrack&status=Overdue", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal(chip, page.FilterChips(FILTER)[0]);
        AssertFitsAPhone(page);

        page.Find($"#{FILTER}-clear").Click();

        Assert.Equal((0, 0), (Sent()[^1].Statuses.Count, Sent()[^1].OwnerIds.Count));
        Assert.Empty(page.FilterChips(FILTER));
    }

    [Fact]
    public void Quick_filters_narrow_the_list_in_one_press_and_let_go_in_another()
    {
        Answer(TOP_ONLY with { Counts = [new GoalStatusCount(GoalStatusFilter.AtRisk, 2)] });
        IRenderedComponent<GoalsPage> page = Show();

        page.Find("#quick-goals-quarter").Click();
        GoalPeriodDates quarter = Assert.Single(Sent()[^1].Periods);
        Assert.Equal(new GoalPeriodDates(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)), quarter);
        Assert.Equal("true", page.Find("#quick-goals-quarter").GetAttribute("aria-pressed"));
        page.Find("#quick-goals-quarter").Click();
        Assert.Empty(Sent()[^1].Periods);

        page.Find("#goals-standing-AtRisk").Click();
        Assert.Equal([GoalStatusFilter.AtRisk], Sent()[^1].Statuses);
    }

    [Theory]
    [InlineData("en", "Goal period: Q2 2025", "Goal owner: Unknown person")]
    [InlineData("ar", "فترة الهدف: الربع الثاني 2025", "مالك الهدف: شخص غير معروف")]
    public void A_filter_no_goal_of_the_list_has_shows_as_a_chip_and_is_taken_off_there(string code, string period, string owner)
    {
        UseLanguage(code);
        Answer(TOP_ONLY with { Goals = [] });
        Navigation.NavigateTo("/goals/organisation?period=2025-04-01_2025-06-30&owner=9999");
        IRenderedComponent<GoalsPage> page = Show();
        Assert.Equal([period, owner], page.FilterChips(FILTER));

        page.Find($"#{FILTER}-chip-period-remove").Click();
        page.Find($"#{FILTER}-chip-owner-remove").Click();

        Assert.Equal((0, 0), (Sent()[^1].Periods.Count, Sent()[^1].OwnerIds.Count));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_number_measured_by_hand_is_typed_in_the_list_and_goes_back_when_it_is_refused()
    {
        UseLanguage("en");
        Answer(TOP_ONLY with { Goals = [TOP_ONLY.Goals[0] with { CanEdit = true, Line = 4 }] });
        TaskCompletionSource<object?> setting = Server.Hold<IGoalProgressService>(service => service.SetValueAsync(default!, default));
        IRenderedComponent<GoalsPage> page = Show();
        string box = $"#goal-value-{PARENT}";
        Assert.Equal("50", page.Find(box).GetAttribute("value"));

        page.Find(box).Change("70");

        page.WaitForAssertion(() => Assert.Contains("70%", page.Find("#goals .goal-standing-facts").TextContent, StringComparison.Ordinal));
        GoalValueForm sent = Assert.Single(Server.Sent<IGoalProgressService, GoalValueForm>(service => service.SetValueAsync(default!, default)));
        Assert.Equal((PARENT, 4, 70m), (sent.GoalId, sent.Line, sent.Number));

        setting.SetException(new RefusedException(Refusal.GoalChangeNotAllowed));

        page.WaitForAssertion(() => Assert.Contains("50%", page.Find("#goals .goal-standing-facts").TextContent, StringComparison.Ordinal));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_filter_can_be_cleared_where_the_reader_has_no_goal_to_see()
    {
        Answer(new GoalList([], [], [], []));
        Navigation.NavigateTo("/goals/organisation?period=2025-04-01_2025-06-30");
        IRenderedComponent<GoalsPage> page = Show();

        page.Find($"#{FILTER}-chip-period-remove").Click();

        Assert.Empty(Sent()[^1].Periods);
        Assert.Empty(page.FindAll($"#{FILTER}-button"));
    }

    [Theory]
    [InlineData("2025-04-01")]
    [InlineData("2025-04-01_")]
    [InlineData("2025-06-30_2025-04-01")]
    public void What_is_no_whole_period_in_the_address_filters_nothing(string period)
    {
        Answer(TOP_ONLY);
        Navigation.NavigateTo($"/goals/organisation?period={period}");

        IRenderedComponent<GoalsPage> page = Show();

        Assert.Empty(Assert.Single(Sent()).Periods);
        Assert.Empty(page.FilterChips(FILTER));
    }

    [Fact]
    public void A_goal_is_added_by_its_name_alone_and_shows_before_the_server_answers()
    {
        Answer(TOP_ONLY);
        Server.Answer<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default), new GoalChoices(true, DefaultServerAnswers.GOAL_CALENDAR));
        TaskCompletionSource<long> made = Server.Hold<IGoalService, long>(service => service.CreateGoalAsync(default!, default));
        IRenderedComponent<GoalsPage> page = Show();

        page.Find("#add-goal").Input("  Plant a forest ");
        page.Find("#add-goal").KeyDown("Enter");

        Assert.Contains("Plant a forest", page.Find("#goals").TextContent, StringComparison.Ordinal);
        Assert.Equal(string.Empty, page.Find("#add-goal").GetAttribute("value") ?? string.Empty);
        page.InvokeAsync(() => made.SetException(new RefusedException(Refusal.GoalChangeNotAllowed)));
        page.WaitForAssertion(() => Assert.DoesNotContain("Plant a forest", page.Find("#goals").TextContent, StringComparison.Ordinal));
        Assert.Equal("Plant a forest", page.Find("#add-goal").GetAttribute("value"));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
        NewGoalForm sent = Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default)));
        Assert.Equal(("Plant a forest", null, new DateOnly(2026, 10, 1)), (sent.Name, sent.TeamId, sent.Period!.StartsOn));
    }

    [Fact]
    public void A_goals_status_is_set_in_its_row_by_who_may_change_it()
    {
        Answer(TOP_ONLY);
        Assert.Empty(Show().FindAll($"button#goal-status-{PARENT}"));
        Answer(TOP_ONLY with { Goals = [TOP_ONLY.Goals[0] with { CanEdit = true }] });
        Server.Hold<IGoalStatusUpdateService, long>(service => service.PostAsync(default!, default));
        IRenderedComponent<GoalsPage> page = Show();

        page.Find($"#goal-status-{PARENT}").Click();
        page.Find($"#goal-status-{PARENT}-option-2").Click();

        Assert.Equal("Off track", page.Find($"#goal-{PARENT} .goal-status").TextContent.Trim());
        Assert.Equal(GoalStatus.OffTrack, Assert.Single(Server.Sent<IGoalStatusUpdateService, NewGoalStatusUpdateForm>(service => service.PostAsync(default!, default))).Value);
    }

    [Fact]
    public void Goals_stay_folded_only_in_the_list_they_were_folded_in_and_are_forgotten_once_gone()
    {
        string kept = $"hasana.folded-goals{GoalLink.ORGANISATION}";
        _storage.Values[$"hasana.folded-goals{GoalLink.MINE}"] = $"{PARENT}";
        _storage.Values[kept] = $"{PARENT}-{CHILD} {PARENT}-88 99 99-{CHILD} {PARENT}-{CHILD}-{GRANDCHILD}-5";
        Answer(UNFOLDED);

        IRenderedComponent<GoalsPage> page = Show();

        Assert.Equal([$"goal-{PARENT}", $"goal-{PARENT}-{CHILD}"], RowsOf(page));
        Assert.Equal($"{PARENT}-{CHILD} {PARENT}-{CHILD}-{GRANDCHILD}-5", _storage.Values[kept]);
        Assert.Equal($"{PARENT}", _storage.Values[$"hasana.folded-goals{GoalLink.MINE}"]);
    }

    [Fact]
    public async Task A_phone_shows_every_goal_as_a_card_whatever_is_folded_on_a_wider_screen()
    {
        _document.IsPhone = true;
        _storage.Values[$"hasana.folded-goals{GoalLink.ORGANISATION}"] = $"{PARENT}";
        Answer(UNFOLDED);
        IRenderedComponent<GoalsPage> page = Show();
        Assert.Equal(3, RowsOf(page).Count);

        await page.InvokeAsync(() => _document.ResizeAsync(false));

        Assert.Single(RowsOf(page));
        Assert.Single(Sent());
    }

    [Theory]
    [InlineData("en", "Back")]
    [InlineData("ar", "رجوع")]
    public void A_goals_page_goes_back_to_where_the_person_came_from_or_to_the_goals_list(string code, string label)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Render<GoalPage>(parameters => parameters.Add(shown => shown.GoalId, DefaultServerAnswers.RENDERS));
        string opened = Navigation.Uri;
        IElement back = page.Find(".page-head > button");
        Assert.Equal(label, back.GetAttribute("aria-label"));
        Assert.Contains("rtl:rotate-180", back.QuerySelector("svg")!.ClassList);

        _document.HasPageBefore = true;
        back.Click();
        Assert.Equal((1, opened), (_document.BackSteps, Navigation.Uri));

        _document.HasPageBefore = false;
        back.Click();
        Assert.Matches("/goals/(organisation|teams/[0-9]+)$", Navigation.Uri);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_result_shows_closed_goals_and_is_no_longer_filtered_by_once_they_are_hidden_again()
    {
        Answer(TOP_ONLY);
        IRenderedComponent<GoalsPage> page = Show();
        page.PickFilter($"{FILTER}-status", "Missed");
        Assert.Equal([GoalStatusFilter.Missed], Sent()[^1].Statuses);
        Assert.True(Sent()[^1].IsClosedShown);

        page.Find("#quick-goals-closed").Click();

        Assert.Equal((0, false), (Sent()[^1].Statuses.Count, Sent()[^1].IsClosedShown));
        Assert.DoesNotContain("status=", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Every goal here is closed.", "No goals match the filters.", "No goals of the Organisation to show.")]
    [InlineData("ar", "كل الأهداف هنا مغلقة.", "لا توجد أهداف تطابق عوامل التصفية.", "لا توجد أهداف للمنظمة لعرضها.")]
    public void An_empty_list_says_whether_goals_are_left_out_or_there_are_none(string code, string onlyClosed, string filtered, string none)
    {
        UseLanguage(code);
        Answer(TOP_ONLY with { Goals = [] });
        IRenderedComponent<GoalsPage> page = Show();
        Assert.Contains(onlyClosed, page.Markup, StringComparison.Ordinal);

        Navigation.NavigateTo($"{GoalLink.ORGANISATION}?status=AtRisk");
        page = Show();
        Assert.Contains(filtered, page.Markup, StringComparison.Ordinal);

        Navigation.NavigateTo(GoalLink.ORGANISATION);
        Answer(new GoalList([], [], [], []));
        page = Show();
        Assert.Contains(none, page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll($"#{FILTER}-button"));
    }

    [Fact]
    public void My_goals_offers_no_owner_to_filter_by()
    {
        Answer(TOP_ONLY);

        IRenderedComponent<GoalsPage> page = Render<GoalsPage>(parameters => parameters.Add(shown => shown.List, "mine"));

        page.Find($"#{FILTER}-button").Click();
        Assert.Equal(["Status", "Goal period"], page.FindAll($"#{FILTER}-field-options button").Select(option => option.TextContent.Trim()));
        Assert.Empty(page.FindAll("#quick-goals-owned"));
    }

    [Theory]
    [InlineData("en", "3 sub-goals")]
    [InlineData("ar", "3 أهداف فرعية")]
    public void A_goals_page_lists_its_sub_goals_as_the_same_cards(string code, string subgoals)
    {
        UseLanguage(code);
        ConnectedGoalRow row = new(DefaultServerAnswers.GOALS[0], 1, HALF, GoalItemCounting.Counted) { SubgoalCount = 3 };
        Server.Answer<IGoalConnectionService, GoalConnections>(service => service.GetConnectionsAsync(0, default), new GoalConnections([row], [], [], false, false));

        IRenderedComponent<GoalPage> page = Render<GoalPage>(parameters => parameters.Add(shown => shown.GoalId, DefaultServerAnswers.RENDERS));

        Assert.Equal(subgoals, page.Find("#sub-goals .goal-cards .goal-subgoals").TextContent);
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find("#sub-goals .goal-owner.is-card-only").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Goals", "At risk", "No status")]
    [InlineData("ar", "الأهداف", "معرّض للخطر", "بلا حالة")]
    public void A_projects_Overview_lists_its_goals_after_its_portfolios(string code, string heading, string status, string none)
    {
        UseLanguage(code);
        ProjectOverview overview = DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Portfolios = [DefaultServerAnswers.PORTFOLIOS[1]],
            Goals = [new GoalRow(RENDERS with { Status = GoalStatus.AtRisk }, HALF), new GoalRow(DefaultServerAnswers.GOALS[0] with { Visibility = ItemVisibility.Private }, null)],
        };

        IRenderedComponent<ProjectOverviewTab> tab = Overview(overview);

        Assert.Equal(heading, tab.Find("#overview-goals-card h2").TextContent);
        Assert.Equal(["overview-portfolios-card", "overview-goals-card"], tab.FindAll(".overview-side > section").Select(section => section.Id).TakeLast(2));
        Assert.Equal([GoalLink.PathOf(DefaultServerAnswers.RENDERS), GoalLink.PathOf(DefaultServerAnswers.GROWTH)], tab.FindAll("#overview-goals a").Select(link => link.GetAttribute("href")));
        Assert.Equal(status, tab.Find("#overview-goals li:nth-child(1) .status-badge").TextContent);
        Assert.NotNull(tab.Find("#overview-goals li:nth-child(1) .goal-standing-facts"));
        Assert.Equal(none, tab.Find("#overview-goals li:nth-child(2) .goal-no-status").TextContent);
        AssertFitsAPhone(tab);
        Assert.Empty(Overview(overview with { Goals = [] }).FindAll("#overview-goals-card"));
    }

    private static List<string?> RowsOf(IRenderedComponent<GoalsPage> page) => page.FindAll("#goals > li").Select(row => row.Id).ToList();

    private IRenderedComponent<GoalsPage> Show() => Render<GoalsPage>(parameters => parameters.Add(page => page.List, "organisation"));

    private IRenderedComponent<ProjectOverviewTab> Overview(ProjectOverview overview) =>
        Render<ProjectOverviewTab>(parameters => parameters.Add(tab => tab.ProjectId, DefaultServerAnswers.LAUNCH).Add(tab => tab.Changes, overview.Shown()));

    private void Answer(GoalList list) => Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), list);

    private IReadOnlyList<GoalsQuery> Sent() => Server.Sent<IGoalService, GoalsQuery>(service => service.GetGoalsAsync(default!, default));
}
