using AngleSharp.Dom;
using Hasana.Server.Client.Browser;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.AccessRequests;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

public sealed class GoalScreenTests : LocalisedContextBase
{
    private static readonly GoalYear CALENDAR_YEAR = GoalYear.Of(new DateOnly(2027, 5, 1), 1);
    private static readonly GoalYear APRIL_YEAR = GoalYear.Of(new DateOnly(2026, 5, 1), 4);

    /// <summary>A period, then its name and months in English and in Arabic.</summary>
    public static readonly TheoryData<GoalPeriod, string, string, string, string> PERIODS = new()
    {
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Year, 1), "2027", "January – December 2027", "2027", "يناير – ديسمبر 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Half, 1), "H1 2027", "January – June 2027", "النصف الأول 2027", "يناير – يونيو 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Half, 2), "H2 2027", "July – December 2027", "النصف الثاني 2027", "يوليو – ديسمبر 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Quarter, 1), "Q1 2027", "January – March 2027", "الربع الأول 2027", "يناير – مارس 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Quarter, 2), "Q2 2027", "April – June 2027", "الربع الثاني 2027", "أبريل – يونيو 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Quarter, 3), "Q3 2027", "July – September 2027", "الربع الثالث 2027", "يوليو – سبتمبر 2027" },
        { CALENDAR_YEAR.PeriodOf(GoalPeriodKind.Quarter, 4), "Q4 2027", "October – December 2027", "الربع الرابع 2027", "أكتوبر – ديسمبر 2027" },
        { APRIL_YEAR.PeriodOf(GoalPeriodKind.Year, 1), "2026/27", "April 2026 – March 2027", "2026/27", "أبريل 2026 – مارس 2027" },
        { APRIL_YEAR.PeriodOf(GoalPeriodKind.Quarter, 1), "Q1 2026/27", "April – June 2026", "الربع الأول 2026/27", "أبريل – يونيو 2026" },
        { APRIL_YEAR.PeriodOf(GoalPeriodKind.Quarter, 4), "Q4 2026/27", "January – March 2027", "الربع الرابع 2026/27", "يناير – مارس 2027" },
    };

    /// <summary>Own dates, then how they read on 8 December 2026 in English and in Arabic.</summary>
    public static readonly TheoryData<DateOnly, DateOnly, string, string> OWN_DATES = new()
    {
        { new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 29), "20 – 29 Dec", "20 – 29 ديسمبر" },
        { new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9), "8 – 9 Dec", "8 – 9 ديسمبر" },
        { new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9), "9 Dec", "9 ديسمبر" },
        { new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 29), "1 Oct – 29 Dec", "1 أكتوبر – 29 ديسمبر" },
        { new DateOnly(2026, 12, 20), new DateOnly(2027, 4, 10), "20 Dec – 10 Apr", "20 ديسمبر – 10 أبريل" },
        { new DateOnly(2028, 3, 5), new DateOnly(2028, 3, 9), "5 – 9 Mar 2028", "5 – 9 مارس 2028" },
    };

    /// <summary>What a goal may be connected to: a sub-goal, an archived project and a Private portfolio, under one parent.</summary>
    private static readonly GoalConnections CONNECTED = new(
        [new ConnectedGoalRow(DefaultServerAnswers.GOALS[1] with { Id = 2, IsOverdue = true }, 1, null, GoalItemCounting.Related)],
        [
            new ConnectedWorkRow(new GoalItem(GoalItemKind.Project, 7), "Launch", "Art", ItemVisibility.Public, IsArchived: true, 30),
            new ConnectedWorkRow(new GoalItem(GoalItemKind.Portfolio, 8), "خريطة الطريق", "Art", ItemVisibility.Private, IsArchived: false, 1),
        ],
        [DefaultServerAnswers.GOALS[0] with { Id = 9 }],
        HasHiddenGoals: false,
        HasHiddenWork: false);

    /// <summary>As <see cref="CONNECTED" />, with the project counted towards a goal measured by Milestones.</summary>
    private static readonly GoalConnections COUNTED = CONNECTED with { Work = [CONNECTED.Work[0] with { Counting = GoalItemCounting.Counted }, CONNECTED.Work[1]] };

    /// <summary>A change to a connected item, then its sentence with and without the item's name in English and in Arabic.</summary>
    public static readonly TheoryData<(GoalActivityKind Kind, GoalItemKind Item), string, string, string, string> ITEM_CHANGES = new()
    {
        { (GoalActivityKind.ItemConnected, GoalItemKind.Goal), "added the sub-goal “Launch”", "added a sub-goal", "أضاف الهدف الفرعي «Launch»", "أضاف هدفًا فرعيًا" },
        { (GoalActivityKind.ItemConnected, GoalItemKind.Project), "connected the project “Launch”", "connected a project", "ربط المشروع «Launch»", "ربط مشروعًا" },
        { (GoalActivityKind.ItemConnected, GoalItemKind.Portfolio), "connected the portfolio “Launch”", "connected a portfolio", "ربط المحفظة «Launch»", "ربط محفظة" },
        { (GoalActivityKind.ItemDisconnected, GoalItemKind.Goal), "removed the sub-goal “Launch”", "removed a sub-goal", "أزال الهدف الفرعي «Launch»", "أزال هدفًا فرعيًا" },
        { (GoalActivityKind.ItemDisconnected, GoalItemKind.Project), "disconnected the project “Launch”", "disconnected a project", "ألغى ربط المشروع «Launch»", "ألغى ربط مشروع" },
        { (GoalActivityKind.ItemDisconnected, GoalItemKind.Portfolio), "disconnected the portfolio “Launch”", "disconnected a portfolio", "ألغى ربط المحفظة «Launch»", "ألغى ربط محفظة" },
        { (GoalActivityKind.ItemReweighted, GoalItemKind.Goal), "changed the weight of the sub-goal “Launch” from 1 to 30", "changed the weight of a sub-goal from 1 to 30", "غيّر وزن الهدف الفرعي «Launch» من 1 إلى 30", "غيّر وزن هدف فرعي من 1 إلى 30" },
        { (GoalActivityKind.ItemReweighted, GoalItemKind.Project), "changed the weight of the project “Launch” from 1 to 30", "changed the weight of a project from 1 to 30", "غيّر وزن المشروع «Launch» من 1 إلى 30", "غيّر وزن مشروع من 1 إلى 30" },
        { (GoalActivityKind.ItemReweighted, GoalItemKind.Portfolio), "changed the weight of the portfolio “Launch” from 1 to 30", "changed the weight of a portfolio from 1 to 30", "غيّر وزن المحفظة «Launch» من 1 إلى 30", "غيّر وزن محفظة من 1 إلى 30" },
    };

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserTextArea _textArea = new();

    public GoalScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserTextArea>(_textArea);
    }

    [Theory]
    [MemberData(nameof(PERIODS))]
    public void A_period_reads_by_its_name_with_its_months_beside_it(GoalPeriod period, string name, string months, string arabicName, string arabicMonths)
    {
        IStringLocalizer<Strings> localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();

        UseLanguage("en");
        Assert.Equal((name, months), (localizer.PeriodName(period, DefaultServerAnswers.GOAL_CALENDAR.Today), period.Months()));
        UseLanguage("ar");
        Assert.Equal((arabicName, arabicMonths), (localizer.PeriodName(period, DefaultServerAnswers.GOAL_CALENDAR.Today), period.Months()));
    }

    [Theory]
    [MemberData(nameof(OWN_DATES))]
    public void Own_dates_read_by_day_and_month_in_the_lists_on_the_goals_page_and_in_its_activity(DateOnly startsOn, DateOnly endsOn, string words, string arabicWords)
    {
        GoalPeriod period = GoalPeriod.Between(startsOn, endsOn);
        Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), DefaultServerAnswers.GoalsAtTop(DefaultServerAnswers.GOALS[0] with { Period = period }));
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with
        {
            Period = period,
            LatestActivity =
            [
                new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, GoalActivityKind.PeriodChanged) { FromPeriod = DefaultServerAnswers.NEXT_YEAR, ToPeriod = period },
            ],
        });

        foreach ((string code, string expected) in new[] { ("en", words), ("ar", arabicWords) })
        {
            UseLanguage(code);
            Assert.Equal(expected, ShowList("organisation").Find("#goals .goal-period").TextContent);
            IRenderedComponent<GoalPage> page = Show();
            Assert.Equal(expected, page.Find("#goal-period-dates").TextContent.Trim());
            Assert.EndsWith(expected, page.Find("#goal-activity .activity-text").TextContent.Trim(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("en", "Goals", "Overdue", "Q3 2026", "No owner", "2027")]
    [InlineData("ar", "الأهداف", "انتهت فترته", "الربع الثالث 2026", "بلا مالك", "2027")]
    public void The_list_shows_each_goal_with_its_owner_and_period_and_marks_an_overdue_one(string code, string heading, string overdue, string period, string none, string later)
    {
        UseLanguage(code);

        IRenderedComponent<GoalsPage> page = ShowList("organisation");

        Assert.Equal(heading, page.Find("h1").TextContent.Trim());
        Assert.Equal("النمو في الخليج", page.Find("#goals li:nth-child(1) a bdi").TextContent);
        Assert.Equal(GoalLink.PathOf(DefaultServerAnswers.GROWTH), page.Find("#goals li:nth-child(1) a").GetAttribute("href"));
        Assert.Equal(overdue, page.Find("#goals li:nth-child(1) .goal-overdue").TextContent);
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find("#goals li:nth-child(1) .goal-owner").TextContent.Trim());
        Assert.Equal(period, page.Find("#goals li:nth-child(1) .goal-period").TextContent);
        Assert.Empty(page.FindAll("#goals li:nth-child(2) .goal-overdue"));
        Assert.Equal(none, page.Find("#goals li:nth-child(2) .goal-owner").TextContent.Trim());
        Assert.Equal(later, page.Find("#goals li:nth-child(2) .goal-period").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Organisation goal")]
    [InlineData("ar", "هدف المنظمة")]
    public void My_goals_tells_what_each_goal_belongs_to(string code, string organisation)
    {
        UseLanguage(code);

        IRenderedComponent<GoalsPage> page = ShowList("mine");

        Assert.Equal([organisation, "Art"], page.FindAll("#goals .goal-team").Select(cell => cell.TextContent.Trim()));
        Assert.Equal([(GoalScope.Mine, (long?)null)], Asked());
        Assert.Equal("true", page.Find("#goals-mine").GetAttribute("aria-selected"));
    }

    [Fact]
    public void The_teams_list_starts_on_a_team_the_person_leads_and_shows_another_once_picked()
    {
        Lead(DefaultServerAnswers.CHARACTERS);
        IRenderedComponent<GoalsPage> page = ShowList("teams");
        page.Pick("goals-team", DefaultServerAnswers.TEAM_LIST.Teams.ToList().FindIndex(team => team.Id == DefaultServerAnswers.ART));

        Assert.EndsWith(GoalLink.TeamPathOf(DefaultServerAnswers.ART), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        page.Render(parameters => parameters.Add(shown => shown.List, null).Add(shown => shown.TeamId, DefaultServerAnswers.ART));
        Assert.Equal([(GoalScope.Team, DefaultServerAnswers.CHARACTERS), (GoalScope.Team, (long?)DefaultServerAnswers.ART)], Asked());
    }

    [Theory]
    [InlineData("en", "organisation", "No goals of the Organisation to show.")]
    [InlineData("ar", "organisation", "لا توجد أهداف للمنظمة لعرضها.")]
    [InlineData("en", "teams", "No goals of this team to show.")]
    [InlineData("ar", "teams", "لا توجد أهداف لهذا الفريق لعرضها.")]
    [InlineData("en", "mine", "You own no goals yet.")]
    [InlineData("ar", "mine", "لا تملك أي هدف بعد.")]
    public void An_empty_list_says_whose_goals_are_missing(string code, string list, string words)
    {
        UseLanguage(code);
        Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), DefaultServerAnswers.GoalsAtTop());

        Assert.Contains(words, ShowList(list).Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Whoever_can_make_no_goal_sees_no_Create_goal()
    {
        Assert.Empty(ShowList("organisation").FindAll("#create-goal-open, #goal-name"));
    }

    [Fact]
    public void A_retired_team_is_offered_no_new_goal_and_its_list_is_not_the_one_to_start_on()
    {
        UseLanguage("en");
        AllowOrganisationGoals();
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead)), DefaultServerAnswers.ART));

        IRenderedComponent<GoalsPage> page = ShowList("teams");

        Assert.Equal((GoalScope.Team, (long?)DefaultServerAnswers.CHARACTERS), Assert.Single(Asked()));
        Assert.Equal(["Organisation goal", "الشخصيات", "Engineering", "Rigging"], page.OptionsOf("goal-team"));
        Assert.Contains("Art", page.OptionsOf("goals-team"));
    }

    [Theory]
    [InlineData("en", "Create goal", "Organisation goal", "Q4 2026", "October – December 2026")]
    [InlineData("ar", "إنشاء هدف", "هدف المنظمة", "الربع الرابع 2026", "أكتوبر – ديسمبر 2026")]
    public void A_goal_starts_with_this_quarter_and_opens_once_made(string code, string create, string organisation, string period, string months)
    {
        UseLanguage(code);
        AllowOrganisationGoals();
        Lead(DefaultServerAnswers.ART);
        IRenderedComponent<GoalsPage> page = ShowList("organisation");

        Assert.Equal(create, page.Find("#create-goal-form button[type=submit]").TextContent);
        Assert.Equal([organisation, "Art"], page.OptionsOf("goal-team"));
        Assert.Contains(period, page.FindAll("#goal-period option").Select(option => option.TextContent));
        Assert.Equal(months, page.Find("#goal-period-months").TextContent);
        page.Find("#goal-name").Change("Grow");
        page.Pick("goal-team", 1);
        page.Find("#create-goal-form").Submit();

        NewGoalForm sent = Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default)));
        Assert.Equal(("Grow", (long?)DefaultServerAnswers.ART, new DateOnly(2026, 10, 1)), (sent.Name, sent.TeamId, sent.Period!.StartsOn));
        Assert.EndsWith(GoalLink.PathOf(DefaultServerAnswers.GROWTH), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "You can pick a team you lead")]
    [InlineData("ar", "يمكنك اختيار فريق تقوده")]
    public void Only_whoever_leads_a_team_is_told_they_can_pick_one(string code, string words)
    {
        UseLanguage(code);
        AllowOrganisationGoals();

        Assert.Empty(ShowList("organisation").FindAll("#goal-team-hint"));
        Lead(DefaultServerAnswers.ART);
        Assert.StartsWith(words, ShowList("organisation").Find("#goal-team-hint").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_year_a_half_and_own_dates_are_picked_in_place_of_a_quarter()
    {
        AllowOrganisationGoals();
        IRenderedComponent<GoalsPage> page = ShowList("organisation");
        page.Find("#goal-name").Change("Grow");

        page.Find("#goal-period-kind-Half").Change(true);
        Assert.Equal("July – December 2026", page.Find("#goal-period-months").TextContent);
        page.Find("#goal-period-kind-Year").Change(true);
        page.Find("#goal-period").Change("2");
        Assert.Equal("January – December 2027", page.Find("#goal-period-months").TextContent);
        page.Find("#goal-period-kind-Custom").Change(true);
        page.Find("#create-goal-form").Submit();

        Assert.Equal(GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)),
            Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default))).Period);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_goal_made_on_a_teams_list_belongs_to_that_team(string code)
    {
        UseLanguage(code);
        AllowOrganisationGoals();
        Lead(DefaultServerAnswers.CHARACTERS);
        IRenderedComponent<GoalsPage> page = ShowList("teams");

        page.Find("#goal-name").Change("Grow");
        page.Find("#create-goal-form").Submit();

        Assert.Equal(DefaultServerAnswers.CHARACTERS, Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default))).TeamId);
    }

    [Theory]
    [InlineData("en", "Organisation goal", "Overdue", "Q3 2026", "July – September 2026", "made the goal")]
    [InlineData("ar", "هدف المنظمة", "انتهت فترته", "الربع الثالث 2026", "يوليو – سبتمبر 2026", "أنشأ الهدف")]
    public void A_goals_page_shows_what_it_is_when_it_runs_and_who_made_it(string code, string of, string overdue, string period, string months, string made)
    {
        UseLanguage(code);

        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal("النمو في الخليج", page.Find("h1").TextContent.Trim());
        Assert.Equal(of, page.Find("#goal-of").TextContent);
        Assert.Equal(overdue, page.Find("#goal-overdue").TextContent);
        Assert.Equal(period, page.Find("#goal-period").TextContent.Trim());
        Assert.Equal(months, page.Find(".overview-fact:has(#goal-period)").GetAttribute("title"));
        Assert.Equal("Dubai", page.Find("#goal-description-text em").TextContent);
        Assert.Equal($"{DefaultServerAnswers.HUDA.Name} {made}", Flat(page.Find("#goal-activity .activity-text").TextContent).Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_reader_who_may_not_change_the_goal_gets_nothing_to_change_it_with()
    {
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });

        IRenderedComponent<GoalPage> page = Show();

        Assert.Empty(page.FindAll("h1 button, .overview-strip button, #edit-goal-description, #add-subgoal"));
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find("#goal-owner").TextContent);
    }

    [Theory]
    [InlineData("en", "Status cadence", new[] { "Weekly", "Every 2 weeks", "Monthly", "Quarterly", "Off" }, "changed the status cadence from Monthly to Quarterly")]
    [InlineData("ar", "وتيرة تحديث الحالة", new[] { "أسبوعيًا", "كل أسبوعين", "شهريًا", "كل ربع سنة", "متوقفة" }, "غيّر وتيرة تحديث الحالة من شهريًا إلى كل ربع سنة")]
    public void Whoever_may_change_the_goal_picks_its_Status_cadence_and_others_read_it(string code, string heading, string[] cadences, string change)
    {
        UseLanguage(code);
        GoalDetail monthly = DefaultServerAnswers.GROWTH_DETAIL with
        {
            StatusCadence = StatusCadence.Monthly,
            LatestActivity =
            [
                new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, GoalActivityKind.StatusCadenceChanged) { FromCadence = StatusCadence.Monthly, ToCadence = StatusCadence.Quarterly },
            ],
        };
        AnswerGoal(monthly);
        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal(heading, page.Find(".overview-fact:has(#goal-cadence) .fact-name").TextContent);
        Assert.Equal(cadences, page.OptionsOf("goal-cadence"));
        Assert.Equal(cadences[2], page.Find("#goal-cadence").TextContent.Trim());
        Assert.Contains(change, Flat(page.Find("#goal-activity .activity-text").TextContent), StringComparison.Ordinal);
        page.Pick("goal-cadence", 3);

        GoalCadenceForm sent = Assert.Single(Server.Sent<IGoalService, GoalCadenceForm>(service => service.SetCadenceAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.GROWTH, StatusCadence.Quarterly), (sent.GoalId, sent.Cadence));

        AnswerGoal(monthly with { CanEdit = false });
        page = Show();
        Assert.Empty(page.FindAll("button#goal-cadence"));
        Assert.Equal(cadences[2], page.Find("#goal-cadence").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Whoever_may_change_the_goal_renames_it_and_changes_its_owner_period_and_description(string code)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#goal-name").Click();
        page.Find("#goal-name-name").Input("Grow");
        page.Find("#goal-name-name").KeyDown("Enter");
        page.Pick("goal-owner", 0);
        page.Pick("goal-period", 0);
        page.Find("#edit-goal-description").Click();
        page.Find("#goal-description").Input("Open in Doha");
        await page.LeaveTextAsync(_textArea, "goal-description");

        Assert.Equal("Grow", Assert.Single(Server.Sent<IGoalService, GoalNameForm>(service => service.RenameAsync(default!, default))).Name);
        Assert.Null(Assert.Single(Server.Sent<IGoalService, GoalOwnerForm>(service => service.SetOwnerAsync(default!, default))).PersonId);
        Assert.Equal(DefaultServerAnswers.GOAL_CALENDAR.Year.PeriodOf(GoalPeriodKind.Year, 1),
            Assert.Single(Server.Sent<IGoalService, GoalPeriodForm>(service => service.SetPeriodAsync(default!, default))).Period);
        GoalDescriptionForm described = Assert.Single(Server.Sent<IGoalService, GoalDescriptionForm>(service => service.DescribeAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.GROWTH, "Open in Doha", true), (described.GoalId, described.Description, described.IsLeaving));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_change_to_the_goal_shows_before_the_server_answers_and_goes_back_when_refused(string code)
    {
        UseLanguage(code);
        TaskCompletionSource<object?> renamed = Server.Hold<IGoalService>(service => service.RenameAsync(default!, default));
        TaskCompletionSource<object?> disowned = Server.Hold<IGoalService>(service => service.SetOwnerAsync(default!, default));
        IRenderedComponent<GoalPage> page = Show();
        string name = page.Find("h1").TextContent.Trim();

        page.Find("#goal-name").Click();
        page.Find("#goal-name-name").Input("Grow");
        page.Find("#goal-name-name").KeyDown("Enter");
        page.Pick("goal-owner", 0);
        Assert.Equal("Grow", page.Find("h1").TextContent.Trim());
        Assert.DoesNotContain(DefaultServerAnswers.HUDA.Name, page.Find(".overview-strip").TextContent, StringComparison.Ordinal);

        await page.InvokeAsync(() => renamed.SetException(new RefusedException(Refusal.GoalChangeNotAllowed)));
        await page.InvokeAsync(() => disowned.SetException(new RefusedException(Refusal.GoalChangeNotAllowed)));
        page.WaitForAssertion(() => Assert.Equal(name, page.Find("h1").TextContent.Trim()));
        page.WaitForAssertion(() => Assert.Contains(DefaultServerAnswers.HUDA.Name, page.Find(".overview-strip").TextContent, StringComparison.Ordinal));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_sub_goal_is_added_by_its_name_alone_under_the_goal_and_shows_at_once()
    {
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanAddSubgoals = true });
        Server.Hold<IGoalService, long>(service => service.CreateGoalAsync(default!, default));
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#add-subgoal").Input("Open in Doha");
        page.Find("#add-subgoal").KeyDown("Enter");

        Assert.Contains("Open in Doha", page.Find("#sub-goals").TextContent, StringComparison.Ordinal);
        NewGoalForm sent = Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default)));
        Assert.Equal(("Open in Doha", (long?)DefaultServerAnswers.GROWTH, DefaultServerAnswers.THIRD_QUARTER), (sent.Name, sent.ParentId, sent.Period));
    }

    [Theory]
    [InlineData("en", ItemVisibility.Private, "Private")]
    [InlineData("ar", ItemVisibility.Private, "خاص")]
    [InlineData("en", ItemVisibility.Public, null)]
    public void A_sub_goal_added_in_place_takes_the_visibility_and_Goal_members_of_the_goal(string code, ItemVisibility visibility, string? badge)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanAddSubgoals = true, Visibility = visibility, Members = [DefaultServerAnswers.HUDA, DefaultServerAnswers.SAAD] });
        Server.Hold<IGoalService, long>(service => service.CreateGoalAsync(default!, default));
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#add-subgoal").Input("Open in Doha");
        page.Find("#add-subgoal").KeyDown("Enter");

        NewGoalForm sent = Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default)));
        Assert.Equal(visibility, sent.Visibility);
        Assert.Equal(visibility == ItemVisibility.Private ? [DefaultServerAnswers.HUDA.Id, DefaultServerAnswers.SAAD.Id] : [], sent.MemberIds);
        IElement row = page.FindAll("#sub-goals li").Single(item => item.TextContent.Contains("Open in Doha", StringComparison.Ordinal));
        Assert.Equal(badge, row.QuerySelector(".badge.badge-ghost")?.TextContent.Trim());
    }

    [Fact]
    public async Task The_people_who_may_own_the_goal_are_read_only_as_the_picker_opens()
    {
        IRenderedComponent<GoalPage> page = Show();
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Goal, DefaultServerAnswers.GROWTH)));
        Assert.Empty(CandidateReads());
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find("#goal-owner").TextContent.Trim());
        TaskCompletionSource<IReadOnlyList<PersonSummary>> reading = Server.HoldNext<IGoalService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default));

        page.Find("#goal-owner").Click();
        Assert.NotEmpty(page.FindAll("#goal-owner-menu .placeholder"));
        reading.SetResult([DefaultServerAnswers.HUDA, DefaultServerAnswers.SAAD]);

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("#goal-owner-options button").Count));
        Assert.Empty(page.FindAll("#goal-owner-menu .placeholder"));
        page.Find("#goal-owner").Click();
        page.Find("#goal-owner").Click();
        Assert.Equal(2, CandidateReads().Count);
    }

    [Theory]
    [InlineData("en", "Hasana removed {0} as Goal owner", "{0} changed the Goal period from Q3 2026 to 2027", "{0} renamed the goal from “Grow” to “Lead”", "{0} changed the Goal owner from {0} to {1}")]
    [InlineData("ar", "Hasana أزال {0} من ملكية الهدف", "{0} غيّر فترة الهدف من الربع الثالث 2026 إلى 2027", "{0} غيّر اسم الهدف من «Grow» إلى «Lead»", "{0} غيّر مالك الهدف من {0} إلى {1}")]
    public void The_activity_tells_each_change_and_what_Hasana_did_itself(string code, string cleared, string period, string renamed, string owner)
    {
        UseLanguage(code);
        GoalActivityView entry = new(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, GoalActivityKind.OwnerChanged);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with
        {
            LatestActivity =
            [
                entry with { Actor = ActorSummary.Of(null, ActorKind.Hasana), FromOwner = DefaultServerAnswers.HUDA },
                entry with { Kind = GoalActivityKind.PeriodChanged, FromPeriod = DefaultServerAnswers.THIRD_QUARTER, ToPeriod = DefaultServerAnswers.NEXT_YEAR },
                entry with { Kind = GoalActivityKind.NameChanged, FromName = "Grow", ToName = "Lead" },
                entry with { FromOwner = DefaultServerAnswers.HUDA, ToOwner = DefaultServerAnswers.SAAD },
            ],
        });

        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal(new[] { cleared, period, renamed, owner }.Select(words => words.Replace("{0}", DefaultServerAnswers.HUDA.Name).Replace("{1}", DefaultServerAnswers.SAAD.Name)),
            page.FindAll("#goal-activity .activity-text").Select(sentence => Flat(sentence.TextContent).Trim()));
    }

    [Theory]
    [InlineData("en", "Show earlier changes")]
    [InlineData("ar", "عرض التغييرات الأقدم")]
    public void Showing_earlier_changes_reads_the_activity_page_by_page(string code, string earlier)
    {
        UseLanguage(code);
        GoalActivityView[] all = Enumerable.Range(0, 25).Select(index => new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED.AddDays(-index), GoalActivityKind.DescriptionChanged, index + 1) { Id = 25 - index }).ToArray();
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { LatestActivity = all.Take(10).ToArray(), HasMoreActivity = true });
        Server.Answer<IGoalService, ActivityQuery, ActivityPage<GoalActivityView>>(service => service.GetActivityAsync(default!, default),
            query => query.Before is { } before ? new(all.Where(entry => entry.Id < before.EntryId).ToArray(), false) : new(all.Take(20).ToArray(), true));
        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal(earlier, page.Find("#goal-activity-earlier").TextContent.Trim());
        page.Find("#goal-activity-earlier").Click();
        Assert.Equal(20, page.FindAll("#goal-activity li").Count);
        page.Find("#goal-activity-earlier").Click();

        Assert.Equal(25, page.FindAll("#goal-activity li").Count);
        Assert.Empty(page.FindAll("#goal-activity-earlier"));
        Assert.NotEmpty(page.FindAll("#description-changes-25"));
        Assert.Equal([null, 6L], Server.Sent<IGoalService, ActivityQuery>(service => service.GetActivityAsync(default!, default)).Select(query => query.Before?.EntryId));
    }

    [Theory]
    [InlineData("en", "Sub-goals", "Related work", "Parent goals", "Archived", "Private", "Overdue")]
    [InlineData("ar", "الأهداف الفرعية", "العمل ذو الصلة", "الأهداف الأعلى", "مؤرشف", "خاص", "انتهت فترته")]
    public void A_goals_page_lists_its_sub_goals_its_work_and_its_parents(string code, string subgoals, string work, string parents, string archived, string restricted, string overdue)
    {
        UseLanguage(code);
        AnswerConnections(CONNECTED);

        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal(subgoals, page.Find("#sub-goals h2").TextContent);
        Assert.Equal(work, page.Find("#connected-work h2").TextContent);
        Assert.Equal(parents, page.Find("#parent-goals h2").TextContent);
        Assert.Equal("/goals/2", page.Find("#goal-item-goal-2 a").GetAttribute("href"));
        Assert.Equal(overdue, page.Find("#goal-item-goal-2 .goal-overdue").TextContent);
        Assert.Equal(["/projects/7", "/portfolios/8"], page.FindAll("#connected-work-list a").Select(link => link.GetAttribute("href")));
        Assert.Equal(archived, page.Find("#goal-item-project-7 .badge").TextContent.Trim());
        Assert.Contains(restricted, page.Find("#goal-item-portfolio-8 .badge").TextContent, StringComparison.Ordinal);
        Assert.Contains("Art", page.Find("#goal-item-project-7").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".goal-weight-cell"));
        Assert.Equal([GoalLink.PathOf(9)], page.FindAll("#parent-goals a").Select(link => link.GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No sub-goals yet.", "No projects or portfolios are connected yet.")]
    [InlineData("ar", "لا أهداف فرعية بعد.", "لا مشاريع ولا محافظ مرتبطة بعد.")]
    public void Only_whoever_may_change_the_goal_sees_empty_lists(string code, string noSubgoals, string noWork)
    {
        UseLanguage(code);

        IRenderedComponent<GoalPage> page = Show();
        Assert.Contains(noSubgoals, page.Find("#sub-goals").TextContent, StringComparison.Ordinal);
        Assert.Contains(noWork, page.Find("#connected-work").TextContent, StringComparison.Ordinal);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });
        Assert.Empty(Show().FindAll("#sub-goals, #connected-work, #parent-goals"));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_goal_sees_weights_but_changes_nothing()
    {
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });
        AnswerCounted(COUNTED);

        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal("30", page.Find("#goal-item-project-7 .goal-weight").TextContent);
        Assert.Empty(page.FindAll("#sub-goals :is(button, input), #goal-projects :is(button, input), #connected-work :is(button, input)"));
    }

    [Theory]
    [InlineData("en", "Connect a goal", "Connect project", "Connect portfolio", "Organisation goal")]
    [InlineData("ar", "ربط هدف", "ربط مشروع", "ربط محفظة", "هدف المنظمة")]
    public void Whoever_may_change_the_goal_picks_what_to_connect_by_team(string code, string goal, string project, string portfolio, string organisation)
    {
        UseLanguage(code);
        Server.Answer<IGoalConnectionService, IReadOnlyList<GoalItemChoice>>(service => service.GetChoicesAsync(0, default, default), [new GoalItemChoice(5, "Installs", null), new GoalItemChoice(6, "الخليج", "Art")]);
        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal([goal, project, portfolio], page.FindAll("#connect-goal, #connect-project, #connect-portfolio").Select(button => button.TextContent.Trim()));
        page.Find("#connect-goal").Click();
        Assert.Equal([organisation, "Art"], page.FindAll("#connect-goal-options .picker-group").Select(group => group.TextContent));
        page.Find("#connect-goal-option-1").Click();
        page.Find("#connect-portfolio").Click();
        page.Find("#connect-portfolio-option-0").Click();

        Assert.Equal([(DefaultServerAnswers.GROWTH, GoalItemKind.Goal, 6L), (DefaultServerAnswers.GROWTH, GoalItemKind.Portfolio, 5L)],
            Server.Sent<IGoalConnectionService, GoalItemForm>(service => service.ConnectAsync(default!, default)).Select(form => (form.GoalId, form.Kind, form.ItemId)));
        Assert.Equal(goal, page.Find("#connect-goal").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Weight", "A weight is a whole number from 1 to 100.", "Remove \u2068Launch\u2069 from the goal")]
    [InlineData("ar", "الوزن", "الوزن عدد صحيح من 1 إلى 100.", "إزالة \u2068Launch\u2069 من الهدف")]
    public void A_weight_is_changed_in_place_and_an_item_is_removed_from_its_row(string code, string weight, string invalid, string remove)
    {
        UseLanguage(code);
        AnswerCounted(COUNTED);
        IRenderedComponent<GoalPage> page = Show();

        Assert.Equal(weight, page.Find("#goal-item-project-7 .cell-words").TextContent);
        foreach (string typed in new[] { "0", "101", "2.5", "many", "" })
        {
            page.Find("#goal-weight-project-7").Change(typed);
            Assert.Equal(invalid, page.Find("#goal-weight-project-7-refusal").TextContent);
        }

        Assert.Empty(Server.CallsTo<IGoalConnectionService>(service => service.SetWeightAsync(default!, default)));
        AnswerConnections(COUNTED with { Work = [COUNTED.Work[0] with { Weight = 100 }] });
        page.Find("#goal-weight-project-7").Change("100");
        Assert.Empty(page.FindAll("#goal-weight-project-7-refusal"));
        Assert.Equal("100", page.Find("#goal-weight-project-7").GetAttribute("value"));
        Assert.Equal(remove, page.Find("#disconnect-project-7").GetAttribute("aria-label"));
        page.Find("#disconnect-project-7").Click();

        GoalItemWeightForm weighed = Assert.Single(Server.Sent<IGoalConnectionService, GoalItemWeightForm>(service => service.SetWeightAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.GROWTH, GoalItemKind.Project, 7L, 100), (weighed.GoalId, weighed.Kind, weighed.ItemId, weighed.Weight));
        GoalItemForm removed = Assert.Single(Server.Sent<IGoalConnectionService, GoalItemForm>(service => service.DisconnectAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.GROWTH, GoalItemKind.Project, 7L), (removed.GoalId, removed.Kind, removed.ItemId));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_weight_typed_in_Arabic_digits_is_saved_and_shows_in_Western_digits(string code)
    {
        UseLanguage(code);
        AnswerCounted(COUNTED);
        IRenderedComponent<GoalPage> page = Show();
        AnswerConnections(COUNTED with { Work = [COUNTED.Work[0] with { Weight = 3 }] });

        page.Find("#goal-weight-project-7").Input("٣");
        page.Find("#goal-weight-project-7").Change("٣");

        Assert.Equal(3, Assert.Single(Server.Sent<IGoalConnectionService, GoalItemWeightForm>(service => service.SetWeightAsync(default!, default))).Weight);
        Assert.Equal("3", page.Find("#goal-weight-project-7").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", Refusal.GoalCycle, "A goal cannot sit under itself, directly or through the goals under it.", "This is no longer connected to the goal.")]
    [InlineData("ar", Refusal.GoalCycle, "لا يمكن أن يندرج الهدف تحت نفسه، مباشرة أو عبر الأهداف التي تحته.", "لم يعد هذا مرتبطًا بالهدف.")]
    [InlineData("en", Refusal.GoalNotConnectable, "This goal can't be connected here.", "This is no longer connected to the goal.")]
    [InlineData("ar", Refusal.GoalNotConnectable, "لا يمكن ربط هذا الهدف هنا.", "لم يعد هذا مرتبطًا بالهدف.")]
    public void A_refused_connection_or_weight_says_why_and_the_saved_weight_shows_again(string code, Refusal refusal, string reason, string gone)
    {
        UseLanguage(code);
        AnswerCounted(COUNTED);
        Server.Answer<IGoalConnectionService, IReadOnlyList<GoalItemChoice>>(service => service.GetChoicesAsync(0, default, default), [new GoalItemChoice(5, "Installs", null)]);
        Server.Refuse<IGoalConnectionService>(service => service.ConnectAsync(default!, default), refusal);
        Server.Refuse<IGoalConnectionService>(service => service.SetWeightAsync(default!, default), Refusal.GoalItemNotConnected);
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#connect-goal").Click();
        page.Find("#connect-goal-option-0").Click();
        page.Find("#goal-weight-project-7").Input("4");
        page.Find("#goal-weight-project-7").Change("4");

        Assert.Contains(reason, page.Find("#sub-goals [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Contains(gone, page.Find("#goal-projects [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Equal("30", page.Find("#goal-weight-project-7").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Private project", "Owned by Art")]
    [InlineData("ar", "مشروع", "Art")]
    public void Work_the_reader_may_not_read_is_one_folded_line_with_a_way_to_ask_for_it(string code, string kind, string team)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });
        AnswerConnections(new GoalConnections([], [], [], HasHiddenGoals: false, HasHiddenWork: true));
        Server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenGoalItemsAsync(0, default), [new HiddenItemRow(AccessItem.OfProject(7), "Art", IsRequested: false)]);

        IRenderedComponent<GoalPage> page = Show();
        Assert.Empty(page.FindAll("#private-items-list"));
        page.Find("#private-items-toggle").Click();
        Assert.Contains(kind, page.Find("#private-items-list").TextContent, StringComparison.Ordinal);
        Assert.Contains(team, Flat(page.Find("#private-items-list").TextContent), StringComparison.Ordinal);
        page.Find("#request-access-Project-7").Click();

        AccessRequestForm asked = Assert.Single(Server.Sent<IAccessRequestService, AccessRequestForm>(service => service.RequestAsync(default!, default)));
        Assert.Equal((AccessItemKind.Project, 7L), (asked.Kind, asked.ItemId));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Private goal", "Organisation goal")]
    [InlineData("ar", "هدف خاص", "هدف المنظمة")]
    public void An_unreadable_sub_goal_shows_only_in_the_banner_and_leaves_no_word_that_there_are_none(string code, string kind, string organisation)
    {
        UseLanguage(code);
        AnswerConnections(new GoalConnections([], [], [], HasHiddenGoals: true, HasHiddenWork: false));
        Server.Answer<IAccessRequestService, IReadOnlyList<HiddenItemRow>>(service => service.GetHiddenGoalItemsAsync(0, default), [new HiddenItemRow(AccessItem.OfGoal(7), null, IsRequested: false)]);

        IRenderedComponent<GoalPage> page = Show();
        page.Find("#private-items-toggle").Click();
        Assert.Equal((kind, organisation), (page.Find("#private-items-list .font-medium").TextContent, page.Find("#private-items-list .text-muted").TextContent));
        Assert.Empty(page.FindAll("#sub-goals .empty-line"));
        Assert.Single(page.FindAll("#connected-work .empty-line"));
        page.Find("#request-access-Goal-7").Click();

        AccessRequestForm asked = Assert.Single(Server.Sent<IAccessRequestService, AccessRequestForm>(service => service.RequestAsync(default!, default)));
        Assert.Equal((AccessItemKind.Goal, 7L), (asked.Kind, asked.ItemId));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Private", "Who can see this goal", "Goal members", "No Goal members yet.")]
    [InlineData("ar", "خاص", "من يستطيع رؤية هذا الهدف", "أعضاء الهدف", "لا يوجد أعضاء في الهدف بعد.")]
    public void Whoever_may_change_the_goal_makes_it_Private_and_adds_and_removes_its_members(string code, string restricted, string visibility, string members, string none)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show();
        Assert.Equal(visibility, page.Find(".overview-fact:has(#goal-visibility) .fact-name").TextContent);
        Assert.Empty(page.FindAll("#goal-members-section"));

        page.Pick("goal-visibility", 1);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { Visibility = ItemVisibility.Private });
        page = Show();

        Assert.Equal(ItemVisibility.Private, Assert.Single(Server.Sent<IGoalService, GoalVisibilityForm>(service => service.SetVisibilityAsync(default!, default))).Visibility);
        Assert.Equal(restricted, page.Find("#goal-visibility").TextContent.Trim());
        Assert.Equal(members, page.Find("#goal-members-section h2").TextContent);
        Assert.Contains(none, page.Find("#goal-members-section").TextContent, StringComparison.Ordinal);
        page.Pick("add-goal-member", 0);
        GoalMemberForm added = Assert.Single(Server.Sent<IGoalService, GoalMemberForm>(service => service.AddMemberAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.GROWTH, added.GoalId);
        Assert.NotEqual(0, added.PersonId);

        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { Visibility = ItemVisibility.Private, Members = [DefaultServerAnswers.SAAD] });
        page = Show();
        Assert.Equal(DefaultServerAnswers.SAAD.Name, page.Find("#goal-members li bdi").TextContent);
        AssertFitsAPhone(page);
        page.Find($"#remove-goal-member-{DefaultServerAnswers.SAAD.Id}").Click();
        Assert.Equal(DefaultServerAnswers.SAAD.Id, Assert.Single(Server.Sent<IGoalService, GoalMemberForm>(service => service.RemoveMemberAsync(default!, default))).PersonId);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_reader_who_may_not_change_a_Private_goal_sees_its_members_but_changes_neither(string code)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false, Visibility = ItemVisibility.Private, Members = [DefaultServerAnswers.SAAD] });

        IRenderedComponent<GoalPage> page = Show();

        Assert.Single(page.FindAll("#goal-members li"));
        Assert.Empty(page.FindAll("button#goal-visibility, #add-goal-member, [id^=remove-goal-member]"));
    }

    [Theory]
    [InlineData("en", "Workspace admins and the leads of teams with no team above them", "People who work on the team's projects")]
    [InlineData("ar", "مسؤولو مساحة العمل وقادة الفرق", "من يعملون على مشاريع الفريق")]
    public void A_goal_made_Private_is_shared_with_the_people_picked_and_says_who_reads_it_already(string code, string ofOrganisation, string ofTeam)
    {
        UseLanguage(code);
        AllowOrganisationGoals();
        Lead(DefaultServerAnswers.ART);
        IRenderedComponent<GoalsPage> page = ShowList("organisation");

        page.Find("#create-goal-open").Click();
        page.Find("#goal-name").Change("Grow");
        page.Find("#goal-visibility").Change("1");
        Assert.Contains(page.FindAll("#create-goal .field-hint"), hint => hint.TextContent.StartsWith(ofOrganisation, StringComparison.Ordinal));
        page.Pick("goal-team", 1);
        Assert.Contains(page.FindAll("#create-goal .field-hint"), hint => hint.TextContent.StartsWith(ofTeam, StringComparison.Ordinal));
        AssertFitsAPhone(page);
        page.Find("#create-goal-form").Submit();

        Assert.Equal(ItemVisibility.Private, Assert.Single(Server.Sent<IGoalService, NewGoalForm>(service => service.CreateGoalAsync(default!, default))).Visibility);
    }

    [Theory]
    [InlineData("en", "Private", "changed who can read this goal from Public to the workspace to Private")]
    [InlineData("ar", "خاص", "غيّر من يقرأ هذا الهدف من عام لمساحة العمل إلى خاص")]
    public void A_Private_goal_is_marked_in_the_list_and_its_activity_tells_when_it_became_so(string code, string restricted, string change)
    {
        UseLanguage(code);
        Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), DefaultServerAnswers.GoalsAtTop(DefaultServerAnswers.GOALS[1] with { Visibility = ItemVisibility.Private }));
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with
        {
            LatestActivity = [new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, GoalActivityKind.VisibilityChanged) { FromVisibility = ItemVisibility.Public, ToVisibility = ItemVisibility.Private }],
        });

        Assert.Equal(restricted, ShowList("organisation").Find("#goals .badge-ghost").TextContent);
        Assert.EndsWith(change, Flat(Show().Find("#goal-activity .activity-text").TextContent).Trim(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ITEM_CHANGES))]
    public void The_activity_tells_what_was_connected_and_leaves_out_a_name_the_reader_may_not_know((GoalActivityKind Kind, GoalItemKind Item) change, string named, string unnamed, string arabicNamed, string arabicUnnamed)
    {
        bool isReweighted = change.Kind == GoalActivityKind.ItemReweighted;
        GoalActivityView entry = new(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, change.Kind)
        {
            ItemKind = change.Item,
            ItemName = "Launch",
            FromWeight = isReweighted ? 1 : null,
            ToWeight = isReweighted ? 30 : null,
        };
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { LatestActivity = [entry, entry with { ItemName = null }] });

        foreach ((string code, string[] sentences) in new[] { ("en", new[] { named, unnamed }), ("ar", [arabicNamed, arabicUnnamed]) })
        {
            UseLanguage(code);
            Assert.Equal(sentences.Select(sentence => $"{DefaultServerAnswers.HUDA.Name} {sentence}"),
                Show().FindAll("#goal-activity .activity-text").Select(sentence => Flat(sentence.TextContent).Trim()));
        }
    }

    [Theory]
    [InlineData("en", "This goal does not exist.")]
    [InlineData("ar", "هذا الهدف غير موجود.")]
    public void A_goal_that_does_not_exist_says_so(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<IGoalService>(service => service.GetGoalAsync(0, default), Refusal.UnknownGoal);

        Assert.Equal(words, Show().Find("h1").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Delete goal", "Its sub-goals and connected work stay as they are. A workspace admin can restore it for 30 days.")]
    [InlineData("ar", "حذف الهدف", "وتبقى أهدافه الفرعية والأعمال المرتبطة به كما هي. يستطيع مسؤول مساحة العمل استعادته خلال 30 يومًا.")]
    public void Deleting_the_goal_asks_first_and_then_leads_to_the_list_it_was_in(string code, string delete, string words)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { TeamId = DefaultServerAnswers.ART, CanEdit = false, CanDelete = true });
        IRenderedComponent<GoalPage> page = Show();
        page.Find("#goal-actions-button").Click();

        Assert.Equal(delete, page.Find("#delete-goal").TextContent.Trim());
        Assert.Contains(words, page.Find("#delete-goal-dialog").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IGoalService>(service => service.DeleteAsync(0, default)));
        AssertFitsAPhone(page);
        page.Find("#delete-goal-confirm").Click();

        Assert.Single(Server.CallsTo<IGoalService>(service => service.DeleteAsync(0, default)));
        Assert.EndsWith(GoalLink.TeamPathOf(DefaultServerAnswers.ART), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Only the lead of the goal’s team")]
    [InlineData("ar", "لا يستطيع حذف هدف الفريق إلا قائد الفريق")]
    public void A_deletion_leaves_the_page_at_once_and_says_who_may_delete_when_it_is_refused(string code, string words)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanDelete = true });
        Server.Refuse<IGoalService>(service => service.DeleteAsync(0, default), Refusal.GoalDeleteNotAllowed);
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#goal-actions-button").Click();
        page.Find("#delete-goal-confirm").Click();

        Assert.Contains("/goals/", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Contains(words, page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Whoever_may_change_but_not_delete_the_goal_gets_no_menu()
    {
        Assert.Empty(Show().FindAll("#goal-actions-button, #delete-goal"));
    }

    [Theory]
    [InlineData("en", "deleted the goal", "restored the goal")]
    [InlineData("ar", "حذف الهدف", "استعاد الهدف")]
    public void The_activity_tells_of_the_deletion_and_the_restore(string code, string deleted, string restored)
    {
        UseLanguage(code);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with
        {
            LatestActivity = [.. new[] { GoalActivityKind.Restored, GoalActivityKind.Deleted }.Select(kind => new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, kind))],
        });

        Assert.Equal([$"{DefaultServerAnswers.HUDA.Name} {restored}", $"{DefaultServerAnswers.HUDA.Name} {deleted}"],
            Show().FindAll("#goal-activity .activity-text").Select(text => Flat(text.TextContent).Trim()));
    }

    [Fact]
    public async Task An_open_page_of_a_goal_that_is_deleted_shows_it_as_not_found()
    {
        IRenderedComponent<GoalPage> page = Show();
        Server.Refuse<IGoalService>(service => service.GetGoalAsync(0, default), Refusal.UnknownGoal);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Goal, DefaultServerAnswers.GROWTH)));

        page.WaitForAssertion(() => Assert.Equal("This goal does not exist.", page.Find("h1").TextContent.Trim()));
    }

    [Fact]
    public async Task The_lists_and_the_goals_page_read_again_when_a_goal_changes()
    {
        IRenderedComponent<GoalsPage> list = ShowList("organisation");
        Assert.Equal([LiveItem.GoalList], _feed.Watching);
        Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), DefaultServerAnswers.GoalsAtTop(DefaultServerAnswers.GOALS[1]));
        await list.InvokeAsync(() => _feed.RaiseAsync(LiveItem.GoalList));
        list.WaitForAssertion(() => Assert.Single(list.FindAll("#goals li")));

        IRenderedComponent<GoalPage> page = Show();
        LiveItem goal = new(LiveItemKind.Goal, DefaultServerAnswers.GROWTH);
        Assert.Contains(goal, _feed.Watching);
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { Name = "Grow" });
        await page.InvokeAsync(() => _feed.RaiseAsync(goal));
        page.WaitForAssertion(() => Assert.Equal("Grow", page.Find("h1").TextContent.Trim()));
    }

    private IRenderedComponent<GoalPage> Show() => Render<GoalPage>(parameters => parameters.Add(page => page.GoalId, DefaultServerAnswers.GROWTH));

    private IRenderedComponent<GoalsPage> ShowList(string list) => Render<GoalsPage>(parameters => parameters.Add(page => page.List, list));

    private void AnswerGoal(GoalDetail goal) => Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), goal);

    /// <summary>Has the goal measured by the Milestones of what <paramref name="connections" /> count.</summary>
    private void AnswerCounted(GoalConnections connections)
    {
        AnswerConnections(connections);
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), DefaultServerAnswers.NO_PROGRESS with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.Milestones) });
    }

    private void AnswerConnections(GoalConnections connections) => Server.Answer<IGoalConnectionService, GoalConnections>(service => service.GetConnectionsAsync(0, default), connections);

    private IReadOnlyList<RecordedCall> CandidateReads() => Server.CallsTo<IGoalService>(service => service.GetOwnerCandidatesAsync(0, default));

    private void AllowOrganisationGoals() =>
        Server.Answer<IGoalService, GoalChoices>(service => service.GetChoicesAsync(default), new GoalChoices(true, DefaultServerAnswers.GOAL_CALENDAR));

    private void Lead(long teamId) =>
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TEAM_LIST with
        {
            Teams = [.. DefaultServerAnswers.TEAM_LIST.Teams.Select(team => team.Id == teamId ? team with { Rights = new TeamRights(null, TeamRight.Lead) } : team)],
        });

    /// <summary>What each read of a list of goals asked for, in order.</summary>
    private IEnumerable<(GoalScope Scope, long? TeamId)> Asked() =>
        Server.Sent<IGoalService, GoalsQuery>(service => service.GetGoalsAsync(default!, default)).Select(query => (query.Scope, query.TeamId));
}
