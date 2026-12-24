using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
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
        { new DateOnly(2026, 12, 20), new DateOnly(2027, 4, 10), "20 Dec – 10 Apr 2027", "20 ديسمبر – 10 أبريل 2027" },
        { new DateOnly(2028, 3, 5), new DateOnly(2028, 3, 9), "5 – 9 Mar 2028", "5 – 9 مارس 2028" },
    };

    private readonly StubChangeFeed _feed = new();

    public GoalScreenTests() => Services.AddSingleton<IChangeFeed>(_feed);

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
        Server.Answer<IGoalService, IReadOnlyList<GoalSummary>>(service => service.GetGoalsAsync(default!, default), [DefaultServerAnswers.GOALS[0] with { Period = period }]);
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
            Assert.Equal(expected, Render<GoalsPage>().Find("#goals .goal-period").TextContent);
            IRenderedComponent<GoalPage> page = Show();
            Assert.Equal(expected, page.Find("#goal-period").TextContent);
            Assert.EndsWith(expected, page.Find("#goal-activity .activity-text").TextContent.Trim(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("en", "Goals", "Overdue", "Q3 2026", "No owner", "2027")]
    [InlineData("ar", "الأهداف", "انتهت فترته", "الربع الثالث 2026", "بلا مالك", "2027")]
    public void The_list_shows_each_goal_with_its_owner_and_period_and_marks_an_overdue_one(string code, string heading, string overdue, string period, string none, string later)
    {
        UseLanguage(code);

        IRenderedComponent<GoalsPage> page = Render<GoalsPage>();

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
        page.Find("#goals-team").Change(DefaultServerAnswers.TEAM_LIST.Teams.ToList().FindIndex(team => team.Id == DefaultServerAnswers.ART).ToString(System.Globalization.CultureInfo.InvariantCulture));

        Assert.EndsWith(GoalLink.TeamPathOf(DefaultServerAnswers.ART), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        page.Render(parameters => parameters.Add(shown => shown.List, null).Add(shown => shown.TeamId, DefaultServerAnswers.ART));
        Assert.Equal([(GoalScope.Team, DefaultServerAnswers.CHARACTERS), (GoalScope.Team, (long?)DefaultServerAnswers.ART)], Asked());
    }

    [Theory]
    [InlineData("en", null, "The Organisation has no goals yet.")]
    [InlineData("ar", null, "لا أهداف للمنظمة بعد.")]
    [InlineData("en", "teams", "This team has no goals yet.")]
    [InlineData("ar", "teams", "لا أهداف لهذا الفريق بعد.")]
    [InlineData("en", "mine", "You own no goals yet.")]
    [InlineData("ar", "mine", "لا تملك أي هدف بعد.")]
    public void An_empty_list_says_whose_goals_are_missing(string code, string? list, string words)
    {
        UseLanguage(code);
        Server.Answer<IGoalService, IReadOnlyList<GoalSummary>>(service => service.GetGoalsAsync(default!, default), Array.Empty<GoalSummary>());

        Assert.Contains(words, ShowList(list).Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Whoever_can_make_no_goal_sees_no_Create_goal()
    {
        Assert.Empty(Render<GoalsPage>().FindAll("#create-goal-open, #goal-name"));
    }

    [Theory]
    [InlineData("en", "Create goal", "Organisation goal", "Q4 2026", "October – December 2026")]
    [InlineData("ar", "إنشاء هدف", "هدف المنظمة", "الربع الرابع 2026", "أكتوبر – ديسمبر 2026")]
    public void A_goal_starts_with_this_quarter_and_opens_once_made(string code, string create, string organisation, string period, string months)
    {
        UseLanguage(code);
        AllowOrganisationGoals();
        Lead(DefaultServerAnswers.ART);
        IRenderedComponent<GoalsPage> page = Render<GoalsPage>();

        Assert.Equal(create, page.Find("#create-goal-form button[type=submit]").TextContent);
        Assert.Equal([organisation, "Art"], page.FindAll("#goal-team option").Select(option => option.TextContent));
        Assert.Contains(period, page.FindAll("#goal-period option").Select(option => option.TextContent));
        Assert.Equal(months, page.Find("#goal-period-months").TextContent);
        page.Find("#goal-name").Change("Grow");
        page.Find("#goal-team").Change("1");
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

        Assert.Empty(Render<GoalsPage>().FindAll("#goal-team-hint"));
        Lead(DefaultServerAnswers.ART);
        Assert.StartsWith(words, Render<GoalsPage>().Find("#goal-team-hint").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_year_a_half_and_own_dates_are_picked_in_place_of_a_quarter()
    {
        AllowOrganisationGoals();
        IRenderedComponent<GoalsPage> page = Render<GoalsPage>();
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
        Assert.Equal(period, page.Find("#goal-period").TextContent);
        Assert.Equal(months, page.Find("#goal-months").TextContent);
        Assert.Equal("Dubai", page.Find("#goal-description-text em").TextContent);
        Assert.Equal($"{DefaultServerAnswers.HUDA.Name} {made}", Flat(page.Find("#goal-activity .activity-text").TextContent).Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_reader_who_may_not_change_the_goal_gets_nothing_to_change_it_with()
    {
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });

        IRenderedComponent<GoalPage> page = Show();

        Assert.Empty(page.FindAll("#rename-goal-open, #goal-owner-card button, #goal-period-card button, #edit-goal-description"));
        Assert.Equal(DefaultServerAnswers.HUDA.Name, page.Find("#goal-owner").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Whoever_may_change_the_goal_renames_it_and_changes_its_owner_period_and_description(string code)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#rename-goal-open").Click();
        page.Find("#goal-new-name").Change("Grow");
        page.Find("#rename-goal-form").Submit();
        page.Find("#goal-owner").Click();
        page.Find("#goal-owner-option-0").Click();
        page.Find("#change-goal-period-open").Click();
        page.Find("#goal-new-period-kind-Year").Change(true);
        page.Find("#change-goal-period-form").Submit();
        page.Find("#edit-goal-description").Click();
        page.Find("#goal-description").Input("Open in Doha");
        page.Find("#goal-description-form").Submit();

        Assert.Equal("Grow", Assert.Single(Server.Sent<IGoalService, GoalNameForm>(service => service.RenameAsync(default!, default))).Name);
        Assert.Null(Assert.Single(Server.Sent<IGoalService, GoalOwnerForm>(service => service.SetOwnerAsync(default!, default))).PersonId);
        Assert.Equal(DefaultServerAnswers.GOAL_CALENDAR.Year.PeriodOf(GoalPeriodKind.Year, 1),
            Assert.Single(Server.Sent<IGoalService, GoalPeriodForm>(service => service.SetPeriodAsync(default!, default))).Period);
        GoalDescriptionForm described = Assert.Single(Server.Sent<IGoalService, GoalDescriptionForm>(service => service.DescribeAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.GROWTH, "Open in Doha", "Open in *Dubai*"), (described.GoalId, described.Description, described.PreviousDescription));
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

    [Fact]
    public void Show_all_reads_the_whole_activity()
    {
        AnswerGoal(DefaultServerAnswers.GROWTH_DETAIL with { HasMoreActivity = true });
        Server.Answer<IGoalService, IReadOnlyList<GoalActivityView>>(service => service.GetActivityAsync(0, default),
            Enumerable.Range(0, 12).Select(index => new GoalActivityView(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED.AddDays(-index), GoalActivityKind.DescriptionChanged, index + 1)).ToArray());
        IRenderedComponent<GoalPage> page = Show();

        page.Find("#goal-activity-all").Click();

        Assert.Equal(12, page.FindAll("#goal-activity li").Count);
        Assert.NotEmpty(page.FindAll("#description-changes-1"));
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

    [Fact]
    public async Task The_lists_and_the_goals_page_read_again_when_a_goal_changes()
    {
        IRenderedComponent<GoalsPage> list = Render<GoalsPage>();
        Assert.Equal([LiveItem.GoalList], _feed.Watching);
        Server.Answer<IGoalService, IReadOnlyList<GoalSummary>>(service => service.GetGoalsAsync(default!, default), [DefaultServerAnswers.GOALS[1]]);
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

    private IRenderedComponent<GoalsPage> ShowList(string? list) => Render<GoalsPage>(parameters => parameters.Add(page => page.List, list));

    private void AnswerGoal(GoalDetail goal) => Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), goal);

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
