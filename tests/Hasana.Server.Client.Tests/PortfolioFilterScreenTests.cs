using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>
///     A portfolio read on 10 December 2026 that lists the nested Spring, with a late project that is At risk, and Autumn, whose two are On track, and then Launch (At risk, late, Art, Sara), Shop (Off track, Games, Omar),
///     Brand (On track, late, Art, Omar), Site (no status, Art, nobody) and the completed Archive (Complete, Art, Sara).
/// </summary>
public sealed class PortfolioFilterScreenTests : LocalisedContextBase
{
    private const long LAUNCH = 21;
    private const long SHOP = 22;
    private const long BRAND = 23;
    private const long SITE = 24;
    private const long ARCHIVE = 25;
    private const long SPRING = 70;
    private const long AUTUMN = 71;
    private const long ART = 3;
    private const long GAMES = 4;
    private const string EVERYTHING = "p70 p71 21 22 23 24";

    private static readonly PersonSummary SARA = new(7, "Sara Nasser", "sara@alnoor.example");
    private static readonly PersonSummary OMAR = new(8, "عمر حداد", "omar@alnoor.example");

    private static readonly PortfolioDetail PORTFOLIO = DefaultServerAnswers.ROADMAP_DETAIL with
    {
        Portfolios =
        [
            Nested(SPRING, "Spring") with { Rollup = new PortfolioRollup(0, 1, 0, new DateOnly(2027, 3, 1)) { ProjectCount = 1, LateCount = 1 } },
            Nested(AUTUMN, "Autumn") with { Rollup = new PortfolioRollup(2, 0, 0, new DateOnly(2027, 1, 1)) { ProjectCount = 2 } },
        ],
        Projects =
        [
            Project((LAUNCH, "Launch"), (StatusUpdateValue.AtRisk, new DateOnly(2026, 12, 1), SARA)) with { Facts = Facts(SARA, 2) },
            Project((SHOP, "Shop"), (StatusUpdateValue.OffTrack, new DateOnly(2026, 12, 20), OMAR)) with { TeamId = GAMES, TeamName = "Games", Facts = Facts(OMAR, 5) },
            Project((BRAND, "Brand"), (StatusUpdateValue.OnTrack, new DateOnly(2026, 11, 1), OMAR)),
            Project((SITE, "موقع"), (null, null, null)),
            Archive(),
        ],
        Rollup = new PortfolioRollup(3, 2, 1, new DateOnly(2027, 3, 1)) { ProjectCount = 8, LateCount = 3, EndedCount = 1, UnsaidCount = 1 },
    };

    private readonly StubBrowserDragging _dragging = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));

    private string Address => Services.GetRequiredService<NavigationManager>().Uri;

    public PortfolioFilterScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), PORTFOLIO);
    }

    [Theory]
    [InlineData("en", "4 projects", "1 completed hidden", "2 of 4 projects", "Owning team: Art", "1 of 4 projects")]
    [InlineData("ar", "4 مشاريع", "مشروع مكتمل واحد مخفي", "2 من 4 مشاريع", "الفريق المالك: Art", "1 من 4 مشاريع")]
    public void Statuses_a_team_an_owner_and_a_finish_combine_and_the_rows_and_the_line_agree(string code, string all, string hidden, string attention, string chip, string one)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.Equal((all, hidden, EVERYTHING), (Count(page), page.Find("#shown-completion").TextContent, Rows(page)));

        Pick(page, (FilterField.ProjectStatus, [nameof(StatusUpdateValue.AtRisk), nameof(StatusUpdateValue.OffTrack)]));
        Assert.Equal((attention, "p70 21 22"), (Count(page), Rows(page)));
        Pick(page, (FilterField.ProjectTeam, [$"{ART}"]));
        Assert.Contains(chip, page.FindAll(".filter-chip-open").Select(Words));
        Pick(page, (FilterField.ProjectOwner, [$"{SARA.Id}"]));
        Pick(page, (FilterField.TargetFinish, [nameof(RelativeDay.LastWeek)]));

        Assert.Equal((one, "p70 21"), (Count(page), Rows(page)));
        AssertFitsAPhone(page);
        page.Find("#filter-clear-all").Click();
        Assert.Equal((all, EVERYTHING), (Count(page), Rows(page)));
        Assert.DoesNotContain($"{FilterAddress.QUERY}=", Address, StringComparison.Ordinal);
    }

    [Fact]
    public void A_status_count_and_the_same_status_in_the_menu_are_one_filter()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find("#standing-AtRisk").Click();
        page.Find("#standing-Unsaid").Click();
        Assert.Equal("p70 21 24", Rows(page));
        Open(page, FilterField.ProjectStatus);
        Assert.Equal(["-none", "AtRisk"], page.FindAll("#filter-new-values-options [aria-checked=true]").Select(value => value.Id!["filter-new-values-".Length..]));
        page.Find("#filter-new-values-AtRisk").Click();
        page.Find("#filter-new-values--none").Click();
        page.Find("#filter-new-values-Complete").Click();

        Assert.Equal(("false", "false", "mixed"), (Pressed(page, "AtRisk"), Pressed(page, "Unsaid"), Pressed(page, "Ended")));
        page.Find("#standing-Ended").Click();
        Assert.Equal("true", Pressed(page, "Ended"));
        page.Find("#standing-Ended").Click();
        Assert.Equal(EVERYTHING, Rows(page));
    }

    [Theory]
    [InlineData("en", "Needs attention", "Late", "Yours")]
    [InlineData("ar", "تحتاج إلى انتباه", "متأخرة", "مشاريعك")]
    public void The_quick_filters_narrow_to_the_projects_that_need_attention_are_late_or_are_the_readers(string code, string attention, string late, string yours)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.Equal([attention, late, yours], page.FindAll("#quick-filters button").Select(button => button.TextContent));

        page.Find("#quick-NeedsAttention").Click();
        Assert.Equal(("p70 21 22", "true", "true"), (Rows(page), Pressed(page, "AtRisk"), Pressed(page, "OffTrack")));
        page.Find("#quick-Late").Click();
        Assert.Equal(("p70 21", "true"), (Rows(page), Pressed(page, "Late")));
        page.Find("#quick-NeedsAttention").Click();
        page.Find("#quick-Late").Click();
        page.Find("#quick-Yours").Click();

        Assert.Equal("p70 p71 22 23", Rows(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Status", "Project owner", "Target finish", "Late", "Owning team", "Start date", "Name")]
    [InlineData("ar", "الحالة", "مالك المشروع", "موعد الانتهاء المستهدف", "متأخر", "الفريق المالك", "تاريخ البدء", "الاسم")]
    public void The_menu_offers_the_fields_of_a_portfolio_with_the_number_of_projects_beside_each_value(string code, params string[] fields)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();

        Open(page, FilterField.ProjectStatus);
        Assert.Equal(fields, page.FindAll("#filter-field-options button").Select(field => field.TextContent.Trim()));
        Assert.Equal(("1", "1", "0"), (CountBeside(page, "AtRisk"), CountBeside(page, "Complete"), CountBeside(page, "OnHold")));
        Pick(page, (FilterField.ProjectTeam, [$"{ART}"]));
        Assert.Equal(("3", "1"), (CountBeside(page, $"{ART}"), CountBeside(page, $"{GAMES}")));
        Open(page, FilterField.ProjectStatus);

        Assert.Equal(("1", "0"), (CountBeside(page, "AtRisk"), CountBeside(page, "OffTrack")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("sh", "p70 p71 22")]
    [InlineData("SHOP", "p70 p71 22")]
    [InlineData("hop", "p70 p71 22")]
    [InlineData("op", "p70 p71")]
    [InlineData("shop-sh", "p70 p71 22")]
    [InlineData("الموقع", "p70 p71 24")]
    [InlineData("nothing", "p70 p71")]
    public void A_name_narrows_to_the_projects_with_its_words_and_keeps_the_nested_portfolios(string words, string rows)
    {
        UseLanguage("en");

        Assert.Equal(rows, Rows(Show(Query(new FilterCondition { Field = FilterField.ProjectName, Operator = FilterOperator.Contains, Values = [words] }))));
    }

    [Fact]
    public void A_negated_condition_keeps_the_projects_the_others_take_out_and_None_keeps_those_without_an_owner()
    {
        UseLanguage("en");

        Assert.Equal("p71 22 23 24", RowsWhere(On((FilterField.ProjectStatus, FilterOperator.IsNot), nameof(StatusUpdateValue.AtRisk))));
        Assert.Equal("p70 p71 21 24", RowsWhere(On((FilterField.ProjectOwner, FilterOperator.IsNot), $"{OMAR.Id}")));
        Assert.Equal("p70 p71 22", RowsWhere(On((FilterField.ProjectTeam, FilterOperator.IsNot), $"{ART}")));
        Assert.Equal("p70 p71 21 23 24", RowsWhere(On((FilterField.ProjectName, FilterOperator.DoesNotContain), "shop")));
        Assert.Equal("p70 p71 24", RowsWhere(new FilterCondition { Field = FilterField.ProjectOwner, Operator = FilterOperator.Is, HasNone = true }));
        Assert.Equal("p70 p71 21 22 23", RowsWhere(new FilterCondition { Field = FilterField.ProjectOwner, Operator = FilterOperator.IsNot, HasNone = true }));
    }

    [Theory]
    [InlineData(FilterOperator.Is, "p70 p71 21")]
    [InlineData(FilterOperator.Before, "p70 p71 23")]
    [InlineData(FilterOperator.After, "p70 p71 22")]
    [InlineData(FilterOperator.OnOrBefore, "p70 p71 21 23")]
    [InlineData(FilterOperator.OnOrAfter, "p70 p71 21 22")]
    [InlineData(FilterOperator.IsEmpty, "p70 p71 24")]
    [InlineData(FilterOperator.IsNotEmpty, "p70 p71 21 22 23")]
    public void A_start_date_is_compared_with_a_day(FilterOperator compared, string rows)
    {
        UseLanguage("en");
        DateOnly day = new(2026, 12, 8);
        Dictionary<long, DateOnly?> starts = new() { [LAUNCH] = day, [SHOP] = day.AddDays(1), [BRAND] = day.AddDays(-1) };
        Answer(PORTFOLIO with { Projects = PORTFOLIO.Projects.Select(row => row with { Facts = row.Facts with { StartDate = starts.GetValueOrDefault(row.ProjectId) } }).ToList() });

        FilterDate? date = FilterFields.IsUnary(compared) ? null : new FilterDate { Kind = RelativeDay.On, On = day };

        Assert.Equal(rows, RowsWhere(new FilterCondition { Field = FilterField.ProjectStartDate, Operator = compared, Date = date }));
    }

    [Fact]
    public void Any_condition_or_every_one_can_be_asked_for_and_a_group_in_the_filter_too()
    {
        UseLanguage("en");
        FilterCondition ofSara = On((FilterField.ProjectOwner, FilterOperator.Is), $"{SARA.Id}");
        FilterCondition ofGames = On((FilterField.ProjectTeam, FilterOperator.Is), $"{GAMES}");
        FilterCondition offTrack = On((FilterField.ProjectStatus, FilterOperator.Is), nameof(StatusUpdateValue.OffTrack));
        FilterCondition onOrOffTrack = On((FilterField.ProjectStatus, FilterOperator.Is), nameof(StatusUpdateValue.OnTrack), nameof(StatusUpdateValue.OffTrack));
        FilterGroup saraOrGames = new() { Of = FilterOf.Projects, IsAny = true, Conditions = [ofSara, ofGames] };

        Assert.Equal("p70 p71 21 22", RowsWhere(saraOrGames));
        Assert.Equal("p70 21 22 23", RowsWhere(new FilterGroup { Of = FilterOf.Projects, IsAny = true, Conditions = [offTrack, QuickFilter.LateProjects()] }));
        Assert.Equal("p71 22", RowsWhere(new FilterGroup { Of = FilterOf.Projects, Conditions = [onOrOffTrack], Groups = [saraOrGames] }));
    }

    [Fact]
    public void A_nested_portfolio_follows_the_status_where_another_field_is_asked_for_too()
    {
        UseLanguage("en");
        FilterCondition onTrack = On((FilterField.ProjectStatus, FilterOperator.Is), nameof(StatusUpdateValue.OnTrack));
        FilterCondition ofSara = On((FilterField.ProjectOwner, FilterOperator.Is), $"{SARA.Id}");

        Assert.Equal("p71", RowsWhere(new FilterGroup { Of = FilterOf.Projects, Conditions = [onTrack, ofSara] }));
        Assert.Equal("p70 p71 21 23", RowsWhere(new FilterGroup { Of = FilterOf.Projects, IsAny = true, Conditions = [onTrack, ofSara] }));
    }

    [Theory]
    [InlineData("Progress", "p70 p71 22 23 21 24")]
    [InlineData("-Progress", "p70 p71 21 23 22 24")]
    public void The_order_by_progress_has_projects_without_tasks_last(string sort, string rows)
    {
        UseLanguage("en");
        Dictionary<long, (int Count, int Completed)> tasks = new() { [LAUNCH] = (4, 3), [SHOP] = (50, 10), [BRAND] = (10, 5) };
        Answer(PORTFOLIO with { Projects = PORTFOLIO.Projects.Select(row => row with { Headline = row.Headline with { TaskCount = tasks.GetValueOrDefault(row.ProjectId).Count, CompletedTaskCount = tasks.GetValueOrDefault(row.ProjectId).Completed } }).ToList() });

        Assert.Equal(rows, Rows(Show($"?{SortAddress.QUERY}={sort}")));
    }

    [Fact]
    public void A_link_shows_the_same_rows_in_the_same_order()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        page.Find("#quick-Late").Click();
        page.Find("#sort-by-TargetFinish").Click();
        page.Find("#display-button").Click();
        page.Find("#show-completed-projects").Change(true);
        Assert.Equal("p70 23 21", Rows(page));

        IRenderedComponent<PortfolioPage> again = Show(new Uri(Address).Query);

        Assert.Equal((Rows(page), Count(page)), (Rows(again), Count(again)));
        Assert.Equal("2 of 5 projects", Count(again));
    }

    [Theory]
    [InlineData("en", "?filter=nonsense&sort=nonsense&show=nonsense", "This filter can't be read, so everything is shown.")]
    [InlineData("ar", "?filter=nonsense&sort=LateTasksdesc&show=", "تعذّرت قراءة عامل التصفية، لذا يُعرض كل شيء.")]
    public void An_address_with_something_unknown_shows_everything(string code, string query, string words)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show(query);

        Assert.Equal((EVERYTHING, words), (Rows(page), page.Find("#filter-unreadable").TextContent));
        page.Find("#standing-AtRisk").Click();
        Assert.Equal("p70 21", Rows(page));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_person_the_page_knows_nothing_of_and_a_filter_of_tasks_narrow_nothing()
    {
        UseLanguage("en");

        IRenderedComponent<PortfolioPage> ofNobody = Show(Query(new FilterCondition { Field = FilterField.ProjectOwner, Operator = FilterOperator.Is, Values = ["999"] }));
        Assert.Equal(EVERYTHING, Rows(ofNobody));
        Assert.Single(ofNobody.FindAll(".filter-chip.is-unavailable"));
        string ofTasks = FilterAddress.Write(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is }] })!;
        Assert.Equal(EVERYTHING, Rows(Show($"?{FilterAddress.QUERY}={Uri.EscapeDataString(ofTasks)}")));
    }

    [Fact]
    public void Narrowing_and_sorting_ask_the_server_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        Server.ClearCalls();

        page.Find("#standing-AtRisk").Click();
        page.Find("#quick-Yours").Click();
        Pick(page, (FilterField.ProjectTeam, [$"{ART}"]));
        page.Find("#sort-by-Name").Click();
        page.Find("#display-button").Click();
        page.Find("#portfolio-sort-Progress").Click();
        page.Find("#show-completed-projects").Change(true);

        Assert.Empty(Server.Routes);
    }

    [Fact]
    public void A_nested_portfolio_hides_only_where_its_counts_answer_the_filter()
    {
        UseLanguage("en");
        FilterCondition atRisk = new() { Field = FilterField.ProjectStatus, Operator = FilterOperator.Is, Values = [nameof(StatusUpdateValue.AtRisk)] };
        FilterCondition onTrack = new() { Field = FilterField.ProjectStatus, Operator = FilterOperator.Is, Values = [nameof(StatusUpdateValue.OnTrack)] };
        FilterCondition ofSara = new() { Field = FilterField.ProjectOwner, Operator = FilterOperator.Is, Values = [$"{SARA.Id}"] };

        Assert.Equal("p70 21", Rows(Show(Query(atRisk))));
        Assert.Equal("p71 23", Rows(Show(Query(onTrack))));
        Assert.Equal("p70 21 23", Rows(Show(Query(QuickFilter.LateProjects()))));
        Assert.Equal("p71 22 24", Rows(Show(Query(new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is, IsNo = true }))));
        Assert.Equal("p70 p71 21", Rows(Show(Query(ofSara))));
    }

    [Fact]
    public void The_rows_of_a_nested_portfolio_opened_in_place_are_narrowed_and_sorted_too()
    {
        UseLanguage("en");
        PortfolioDetail inside = PORTFOLIO with { Id = SPRING, Portfolios = [] };
        Server.Answer<IPortfolioService, long, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), id => id == SPRING ? inside : PORTFOLIO);
        IRenderedComponent<PortfolioPage> page = Show();
        page.Find($"#portfolio-open-{SPRING}").Click();

        page.Find("#quick-Late").Click();
        page.Find("#sort-by-Name").Click();

        Assert.Equal([$"nested-{SPRING}-project-{BRAND}", $"nested-{SPRING}-project-{LAUNCH}"], page.FindAll("tr.is-nested").Select(row => row.Id));
        Assert.Equal("2 of 4 projects", Count(page));
    }

    [Fact]
    public void The_owners_and_teams_of_a_nested_portfolio_can_be_picked_once_it_is_opened_in_place()
    {
        UseLanguage("en");
        PersonSummary huda = new(9, "Huda", "huda@alnoor.example");
        PortfolioProjectRow ofHuda = Project((31, "Film"), (null, null, huda)) with { TeamId = 6, TeamName = "Cinema" };
        PortfolioDetail inside = PORTFOLIO with { Id = SPRING, Portfolios = [Nested(AUTUMN, "Autumn")], Projects = [ofHuda, Project((32, "Poster"), (null, null, SARA))] };
        PortfolioDetail deeper = PORTFOLIO with { Id = AUTUMN, Portfolios = [], Projects = [ofHuda with { ProjectId = 33, TeamId = 7, TeamName = "Deep" }] };
        Server.Answer<IPortfolioService, long, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), id => id == SPRING ? inside : id == AUTUMN ? deeper : PORTFOLIO);
        IRenderedComponent<PortfolioPage> page = Show();
        Open(page, FilterField.ProjectOwner);
        Assert.Empty(page.FindAll($"#filter-new-values-{huda.Id}"));

        page.Find($"#portfolio-open-{SPRING}").Click();
        page.Find($"#nested-{SPRING}-open-{AUTUMN}").Click();
        Open(page, FilterField.ProjectTeam);
        Assert.Equal(["Art", "Cinema", "Deep", "Games"], page.FindAll("#filter-new-values-options .filter-option-words").Select(Words));
        Pick(page, (FilterField.ProjectOwner, [$"{huda.Id}"]));

        Assert.Equal([$"nested-{SPRING}-portfolio-{AUTUMN}", $"nested-{AUTUMN}-project-33", $"nested-{SPRING}-project-31"], page.FindAll("tr.is-nested").Select(row => row.Id));
        Assert.Empty(page.FindAll(".filter-chip.is-unavailable"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_reader_sorts_a_portfolio_that_lists_only_nested_ones(string code)
    {
        UseLanguage(code);
        Answer(PORTFOLIO with { CanEdit = false, Projects = [] });
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find("#display-button").Click();
        page.Find("#portfolio-sort-Name").Click();

        Assert.Equal("p71 p70", Rows(page));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_numbers_beside_the_values_are_counted_once_until_the_filter_changes()
    {
        UseLanguage("en");
        int counted = 0;
        FilterOffer offer = new(FilterOf.Projects, PortfolioFilter.ChoicesOf(PORTFOLIO, null), PortfolioFilter.FIELDS) { CountOf = _ => ++counted };
        IRenderedComponent<FilterBuilder> menu = Render<FilterBuilder>(parameters => parameters.Add(builder => builder.Offer, offer));
        menu.Find("#filter-button").Click();
        int once = counted;
        Assert.Equal(menu.FindAll("#filter-new-values-options .filter-option-count").Count, once);

        menu.Render(parameters => parameters.Add(builder => builder.Count, 3));
        Assert.Equal(once, counted);
        menu.Find("#filter-new-values-AtRisk").Click();

        Assert.Equal(2 * once, counted);
    }

    [Theory]
    [InlineData("en", "No project here matches the filter.")]
    [InlineData("ar", "لا يوجد هنا مشروع يطابق عامل التصفية.")]
    public void The_timeline_follows_the_filter_and_says_when_it_lets_nothing_through(string code, string none)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show($"?{PortfolioLink.VIEW_QUERY}={PortfolioLink.TIMELINE_VIEW}");
        Assert.Equal(6, page.FindAll("#timeline-grid .timeline-body > .timeline-row:not(.is-section)").Count);

        page.Find("#standing-OffTrack").Click();
        Assert.Contains("Shop", Assert.Single(page.FindAll("#timeline-grid .timeline-body > .timeline-row:not(.is-section)")).TextContent, StringComparison.Ordinal);
        page.Find("#quick-Late").Click();

        Assert.Equal(none, page.Find("#timeline-empty").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Sorted by \u2068Late tasks\u2069, descending", "Only completed projects match the filter, and they are hidden.")]
    [InlineData("ar", "مرتّب حسب \u2068المهام المتأخرة\u2069، تنازليًا", "لا يطابق عامل التصفية إلا مشاريع مكتملة، وهي مخفية.")]
    public void The_line_says_the_order_and_a_filter_only_hidden_projects_match_says_so(string code, string sorted, string completed)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show(Query(new FilterCondition { Field = FilterField.ProjectName, Operator = FilterOperator.Contains, Values = ["archive"] }));
        page.Find("#sort-by-LateTasks").Click();
        Assert.Equal(sorted, page.Find("#shown-order").TextContent);
        Assert.Equal("p70 p71", Rows(page));
        Assert.Empty(page.FindAll("#portfolio-empty"));

        Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), PORTFOLIO with { Portfolios = [] });
        page = Show(new Uri(Address).Query);
        Assert.Equal(completed, page.Find("#portfolio-empty").TextContent.Trim());
        page.Find("#show-hidden-tasks").Click();

        Assert.Equal($"{ARCHIVE}", Rows(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("Name", "p71 p70 23 21 22 24", "p70 p71 24 22 21 23")]
    [InlineData("Status", "p70 p71 23 21 22 24", "p70 p71 22 21 23 24")]
    [InlineData("TargetFinish", "p71 p70 23 21 22 24", "p70 p71 22 21 23 24")]
    [InlineData("OwningTeam", "p70 p71 21 23 24 22", "p70 p71 22 21 23 24")]
    [InlineData("ProjectOwner", "p70 p71 21 22 23 24", "p70 p71 22 23 21 24")]
    [InlineData("LateTasks", "p70 p71 22 21 23 24", "p70 p71 23 24 21 22")]
    public void A_heading_sorts_the_nested_portfolios_and_then_the_projects_and_a_third_press_gives_the_own_order_back(string sort, string once, string twice)
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find($"#sort-by-{sort}").Click();
        Assert.Equal(once, Rows(page));
        Assert.Equal(sort == "LateTasks" ? "descending" : "ascending", page.Find($"th:has(#sort-by-{sort})").GetAttribute("aria-sort"));
        page.Find($"#sort-by-{sort}").Click();
        Assert.Equal(twice, Rows(page));
        page.Find($"#sort-by-{sort}").Click();

        Assert.Equal(EVERYTHING, Rows(page));
        Assert.Empty(page.FindAll("th[aria-sort]"));
    }

    [Fact]
    public async Task A_sorted_portfolio_cannot_be_dragged_and_keeps_its_own_order()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.NotEmpty(page.FindAll("[id^=move-]"));

        page.Find("#sort-by-Name").Click();
        Assert.Empty(page.FindAll("[id^=move-], tr[data-drag-id]"));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(100 + LAUNCH, null, 6)));

        Assert.Empty(Server.Sent<IPortfolioService, MovePortfolioItemForm>(service => service.MoveItemAsync(default!, default)));
    }

    [Fact]
    public async Task A_row_dropped_among_narrowed_rows_goes_right_after_the_one_above_it()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        page.Find("#quick-NeedsAttention").Click();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(100 + LAUNCH, null, 3)));

        MovePortfolioItemForm sent = Assert.Single(Server.Sent<IPortfolioService, MovePortfolioItemForm>(service => service.MoveItemAsync(default!, default)));
        Assert.Equal((100 + LAUNCH, 100 + BRAND), (sent.ItemId, sent.BeforeItemId));
    }

    private static PortfolioProjectFacts Facts(PersonSummary? owner, int lateTasks) => DefaultServerAnswers.LAUNCH_FACTS with { Owner = owner, LateTaskCount = lateTasks };

    private static PortfolioProjectRow Archive()
    {
        PortfolioProjectRow row = Project((ARCHIVE, "Archive"), (StatusUpdateValue.Complete, new DateOnly(2026, 10, 1), SARA));
        return row with { Headline = row.Headline with { IsCompleted = true, IsLate = false } };
    }

    private static NestedPortfolioRow Nested(long id, string name) => new(100 + id, id, name, ItemVisibility.Public, "Art", PortfolioRollup.None, []);

    private static PortfolioProjectRow Project((long Id, string Name) known, (StatusUpdateValue? Status, DateOnly? Finish, PersonSummary? Owner) told) => DefaultServerAnswers.LAUNCH_ROW with
    {
        ItemId = 100 + known.Id,
        ProjectId = known.Id,
        Name = known.Name,
        TeamId = ART,
        TeamName = "Art",
        Headline = DefaultServerAnswers.LAUNCH_HEADLINE with { Status = new ProjectStatusReadout(told.Status), TargetFinish = told.Finish, IsLate = told.Finish < new DateOnly(2026, 12, 10) },
        Facts = Facts(told.Owner, 0),
    };

    /// <summary>The ids of the rows of the portfolio's own items, those of nested portfolios after a "p".</summary>
    private static string Rows(IRenderedComponent<PortfolioPage> page) =>
        string.Join(' ', page.FindAll("tr[id^=portfolio-portfolio-], tr[id^=portfolio-project-]").Select(row => row.Id!.Replace("portfolio-portfolio-", "p").Replace("portfolio-project-", string.Empty)));

    private static string Count(IRenderedComponent<PortfolioPage> page) => page.Find("#shown-count").TextContent;

    private static string Words(AngleSharp.Dom.IElement element) => element.TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private static string? Pressed(IRenderedComponent<PortfolioPage> page, string standing) => page.Find($"#standing-{standing}").GetAttribute("aria-pressed");

    private static string CountBeside(IRenderedComponent<PortfolioPage> page, string value) => page.Find($"#filter-new-values-{value} .filter-option-count").TextContent;

    /// <summary>Opens <paramref name="field" /> in the Filter menu, and the menu where it is closed.</summary>
    private static void Open(IRenderedComponent<PortfolioPage> page, FilterField field)
    {
        if (page.FindAll("#filter-field-options").Count == 0)
            page.Find("#filter-button").Click();

        page.Find($"#filter-field-{field}").Click();
    }

    private static void Pick(IRenderedComponent<PortfolioPage> page, (FilterField Field, string[] Values) asked)
    {
        Open(page, asked.Field);
        foreach (string value in asked.Values)
            page.Find($"#filter-new-values-{value}").Click();
    }

    private static FilterCondition On((FilterField Field, FilterOperator Compared) test, params string[] values) => new() { Field = test.Field, Operator = test.Compared, Values = [.. values] };

    private static string Query(FilterCondition condition) => Query(new FilterGroup { Of = FilterOf.Projects, Conditions = [condition] });

    private static string Query(FilterGroup filter) => $"?{FilterAddress.QUERY}={Uri.EscapeDataString(FilterAddress.Write(filter)!)}";

    private string RowsWhere(FilterCondition condition) => Rows(Show(Query(condition)));

    private string RowsWhere(FilterGroup filter) => Rows(Show(Query(filter)));

    private void Answer(PortfolioDetail detail) => Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IRenderedComponent<PortfolioPage> Show(string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP) + query);
        return Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP)
            .AddCascadingValue(new SignedInPerson(OMAR.Id, OMAR.Name, false, HasLetterShortcuts: true))
            .AddCascadingValue(new WorkingCalendar(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), _clock)));
    }
}
