using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>
///     A portfolio whose items stand in Risk's options Low, Medium and High: Launch, Shop and the nested Launches are High, Brand and Site are Low, Ideas has none and Medium is nobody's;
///     the portfolio lists Launches, then Launch, Brand, Shop, Ideas and Site.
/// </summary>
public sealed class PortfolioGroupingScreenTests : LocalisedContextBase
{
    private const long BUDGET = 2;
    private const long RISK = 3;
    private const long STAGE = 4;
    private const long LOW = 11;
    private const long HIGH = 13;
    private const long LAUNCH = 21;
    private const long BRAND = 22;
    private const long SHOP = 23;
    private const long IDEAS = 24;
    private const long SITE = 25;
    private const long NESTED = 70;

    private static readonly IReadOnlyList<PortfolioFieldSummary> FIELDS =
    [
        new(1, "Note", CustomFieldKind.Text, []),
        new(BUDGET, "Budget", CustomFieldKind.Number, []),
        new(RISK, "Risk", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(LOW, "Low"), new CustomFieldOptionSummary(12, "Medium"), new CustomFieldOptionSummary(HIGH, "عالية")]),
        new(STAGE, "Stage", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(31, "Early")]),
    ];

    private static readonly PortfolioDetail PORTFOLIO = DefaultServerAnswers.ROADMAP_DETAIL with
    {
        Fields = FIELDS,
        Portfolios = [new NestedPortfolioRow(100 + NESTED, NESTED, "Launches", ItemVisibility.Public, "Art", new PortfolioRollup(1, 0, 0, new DateOnly(2027, 3, 1)), [Risk(HIGH)])],
        Projects = [Project(LAUNCH, HIGH), Project(BRAND, LOW), Project(SHOP, HIGH), Project(IDEAS, null), Project(SITE, LOW)],
    };

    private readonly StubBrowserDragging _dragging = new();
    private readonly List<string> _said = new();

    private string Address => Services.GetRequiredService<NavigationManager>().Uri;

    public PortfolioGroupingScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Answer(PORTFOLIO);
    }

    [Theory]
    [InlineData("en", "Display", "No grouping", "Display: \u2068Group: \u2068Risk\u2069\u2069", "No value")]
    [InlineData("ar", "العرض", "بدون تجميع", "العرض: \u2068التجميع: \u2068Risk\u2069\u2069", "بلا قيمة")]
    public void The_menu_offers_the_Dropdown_fields_and_a_pick_groups_the_items_in_the_order_of_the_options(string code, string closed, string none, string picked, string noValue)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.Equal(closed, page.Find("#display-button").TextContent.Trim());
        Assert.Empty(page.FindAll(".task-group-title"));

        page.Find("#display-button").Click();
        Assert.Equal([none, "Risk", "Stage"], page.FindAll("[id^=group-by-]").Select(choice => choice.TextContent.Trim()));
        page.Find($"#group-by-field-{RISK}").Click();

        Assert.EndsWith($"?{PortfolioLink.GROUP_BY_QUERY}={RISK}", Address, StringComparison.Ordinal);
        Assert.Equal(picked, page.Find("#display-button").GetAttribute("aria-label"));
        Assert.Equal(["Low 2", "عالية 3", $"{noValue} 1"], Titles(page));
        Assert.Equal([$"{LOW}: 22 25", $"{HIGH}: 70 21 23", "none: 24"], Groups(page));
        AssertFitsAPhone(page);

        page.Find("#group-by-None").Click();
        Assert.Empty(page.FindAll(".task-group-title"));
        Assert.DoesNotContain(PortfolioLink.GROUP_BY_QUERY + "=", Address, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Save as default for everyone")]
    [InlineData("ar", "حفظ كافتراضي للجميع")]
    public void An_editor_saves_the_grouping_shown_for_everyone_and_nothing_once_it_is_the_saved_one(string code, string save)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();
        page.Find("#display-button").Click();
        Assert.Empty(page.FindAll("#save-grouping"));

        page.Find($"#group-by-field-{RISK}").Click();
        Assert.Equal(save, page.Find("#save-grouping").TextContent.Trim());
        TaskCompletionSource<object?> saving = Server.Hold<IPortfolioService>(service => service.SetGroupingAsync(default!, default));
        page.Find("#save-grouping").Click();

        Assert.Empty(page.FindAll("#save-grouping"));
        PortfolioGroupingForm sent = Assert.Single(Saved());
        Assert.Equal((DefaultServerAnswers.ROADMAP, (long?)RISK), (sent.PortfolioId, sent.FieldId));
        saving.SetException(new RefusedException(Refusal.PortfolioChangeNotAllowed));
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_reader_opens_the_saved_grouping_and_picks_none_or_another_for_themselves_alone()
    {
        UseLanguage("en");
        Answer(PORTFOLIO with { CanEdit = false, GroupFieldId = RISK });
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.Equal(3, Titles(page).Count);
        Assert.Equal("Display", page.Find("#display-button").GetAttribute("aria-label"));
        Assert.DoesNotContain("filter-on", page.Find("#display-button").ClassList);

        page.Find("#display-button").Click();
        page.Find("#group-by-None").Click();

        Assert.EndsWith($"?{PortfolioLink.GROUP_BY_QUERY}={PortfolioLink.NO_GROUP}", Address, StringComparison.Ordinal);
        Assert.Empty(Titles(page));
        Assert.Equal("Display", page.Find("#display-button").GetAttribute("aria-label"));
        Assert.Empty(page.FindAll("#save-grouping"));
        page.Find($"#group-by-field-{STAGE}").Click();
        Assert.Equal(["No value 6"], Titles(page));
        page.Find($"#group-by-field-{RISK}").Click();
        Assert.EndsWith($"?{PortfolioLink.GROUP_BY_QUERY}={RISK}", Address, StringComparison.Ordinal);
        Assert.Empty(Saved());
    }

    [Fact]
    public void Rows_the_person_opened_stay_open_when_the_grouping_changes()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        page.Find($"#portfolio-open-{NESTED}").Click();
        page.Find($"#portfolio-project-{BRAND}-more").Click();

        page.Find("#display-button").Click();
        page.Find($"#group-by-field-{RISK}").Click();

        Assert.Equal("true", page.Find($"#portfolio-open-{NESTED}").GetAttribute("aria-expanded"));
        Assert.Equal("true", page.Find($"#portfolio-project-{BRAND}-more").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("none", 0)]
    [InlineData("4", 1)]
    [InlineData("2", 3)]
    [InlineData("99", 3)]
    [InlineData("Assignee", 3)]
    public void The_address_says_the_grouping_and_one_that_names_no_Dropdown_shows_the_saved_one(string by, int groups)
    {
        UseLanguage("en");
        Answer(PORTFOLIO with { GroupFieldId = RISK });

        Assert.Equal(groups, Titles(Show($"?{PortfolioLink.GROUP_BY_QUERY}={by}")).Count);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_portfolio_without_a_Dropdown_offers_no_grouping(string code)
    {
        UseLanguage(code);
        Answer(PORTFOLIO with { Fields = [.. FIELDS.Take(2)] });

        IRenderedComponent<PortfolioPage> page = Show();
        page.Find("#display-button").Click();

        Assert.Empty(page.FindAll("[id^=group-by-]"));
    }

    [Fact]
    public void The_groups_hold_what_the_filter_lets_through_in_the_order_picked()
    {
        UseLanguage("en");
        FilterCondition not23 = new() { Field = FilterField.ProjectName, Operator = FilterOperator.DoesNotContain, Values = [$"{SHOP}"] };
        string filter = Uri.EscapeDataString(FilterAddress.Write(new FilterGroup { Of = FilterOf.Projects, Conditions = [not23] })!);

        IRenderedComponent<PortfolioPage> page = Show($"?{PortfolioLink.GROUP_BY_QUERY}={RISK}&{FilterAddress.QUERY}={filter}&{SortAddress.QUERY}=-Name");

        Assert.Equal(["Low: 25 22", "عالية: 70 21", "No value: 24"], page.FindAll("tbody:has(.task-group-title)").Select(group => $"{group.QuerySelector(".task-group-title")!.Children[0].TextContent.Trim()}: {string.Join(' ', group.QuerySelectorAll("tr[id^=portfolio-p]").Select(row => row.Id!.Split('-')[^1]))}"));
    }

    [Theory]
    [InlineData("en", "To move an item to another group, change its value in the \u2068Risk\u2069 column.")]
    [InlineData("ar", "لنقل عنصر إلى مجموعة أخرى، غيّر قيمته في عمود \u2068Risk\u2069.")]
    public async Task A_drop_into_another_group_moves_nothing_and_says_why(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = ShowGrouped();
        Services.GetRequiredService<IShortcuts>().Said += Keep;

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(100 + LAUNCH, null, 1, Group: $"{LOW}")));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(100 + LAUNCH, null, 1, Group: "none")));

        Assert.Equal([words, words], _said);
        Assert.Empty(Moves());
        Services.GetRequiredService<IShortcuts>().Said -= Keep;
    }

    [Theory]
    [InlineData(LAUNCH, HIGH, 3, IDEAS, "70 23 21")]
    [InlineData(SHOP, HIGH, 2, LAUNCH, "70 23 21")]
    [InlineData(BRAND, LOW, 2, null, "25 22")]
    [InlineData(SITE, LOW, 1, BRAND, "25 22")]
    public async Task A_drop_within_its_group_moves_a_project_beside_those_of_the_group(long projectId, long group, int position, long? before, string order)
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = ShowGrouped();
        Server.Hold<IPortfolioService>(service => service.MoveItemAsync(default!, default));

        _ = page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(100 + projectId, null, position, Group: $"{group}")));

        await page.WaitForAssertionAsync(() => Assert.Contains($"{group}: {order}", Groups(page)));
        MovePortfolioItemForm sent = Assert.Single(Moves());
        Assert.Equal((100 + projectId, 100 + before), (sent.ItemId, sent.BeforeItemId));
    }

    [Fact]
    public void An_arrow_key_moves_an_item_among_those_of_its_group_and_not_past_it()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = ShowGrouped();
        Server.Hold<IPortfolioService>(service => service.MoveItemAsync(default!, default));

        page.Find($"#move-{100 + BRAND}").KeyDown("ArrowUp");
        page.Find($"#move-{100 + IDEAS}").KeyDown("ArrowDown");
        Assert.Empty(Moves());
        page.Find($"#move-{100 + SITE}").KeyDown("ArrowUp");

        Assert.Equal([$"{LOW}: 25 22", $"{HIGH}: 70 21 23", "none: 24"], Groups(page));
    }

    [Fact]
    public void Dragging_goes_on_for_the_lists_of_the_groups_as_they_come_and_go()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = Show();
        Assert.Equal(1, _dragging.Enabled);

        page.Find("#display-button").Click();
        page.Find($"#group-by-field-{RISK}").Click();

        Assert.Equal((2, true), (_dragging.Enabled, _dragging.IsDragging));
    }

    [Fact]
    public void Another_value_moves_an_item_to_its_group_at_once()
    {
        UseLanguage("en");
        IRenderedComponent<PortfolioPage> page = ShowGrouped();
        Server.Hold<IPortfolioFieldService>(service => service.SetValueAsync(default!, default));

        page.Find($"#portfolio-value-{100 + IDEAS}-{RISK}").Change("2");

        Assert.Equal([$"{LOW}: 22 25", "12: 24", $"{HIGH}: 70 21 23"], Groups(page));
    }

    [Fact]
    public void What_a_nested_portfolio_holds_stays_under_it_ungrouped()
    {
        UseLanguage("en");
        PortfolioDetail inside = PORTFOLIO with { Id = NESTED, Portfolios = [], GroupFieldId = RISK, Projects = [Project(31, LOW), Project(32, HIGH)] };
        Server.Answer<IPortfolioService, long, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), id => id == NESTED ? inside : PORTFOLIO);
        IRenderedComponent<PortfolioPage> page = ShowGrouped();

        page.Find($"#portfolio-open-{NESTED}").Click();

        Assert.Equal(["Low 2", "عالية 3", "No value 1"], Titles(page));
        Assert.Equal([$"nested-{NESTED}-project-31", $"nested-{NESTED}-project-32"], page.FindAll($"tbody[data-group='{HIGH}'] > tr.is-nested").Select(row => row.Id));
    }

    [Fact]
    public void A_portfolio_with_nothing_to_show_says_so_without_a_heading()
    {
        UseLanguage("en");
        Answer(PORTFOLIO with { Portfolios = [], Projects = [] });

        IRenderedComponent<PortfolioPage> page = ShowGrouped();

        Assert.NotEmpty(page.FindAll("#portfolio-empty"));
        Assert.Empty(Titles(page));
    }

    [Theory]
    [InlineData("en", "No value")]
    [InlineData("ar", "بلا قيمة")]
    public void The_timeline_parts_its_bars_under_a_band_for_each_group_that_has_one(string code, string noValue)
    {
        UseLanguage(code);
        PortfolioProjectRow undated = Project(BRAND, LOW);
        undated = undated with { Headline = undated.Headline with { TargetFinish = null }, Facts = undated.Facts with { StartDate = null } };
        Answer(PORTFOLIO with { Projects = [undated, Project(LAUNCH, HIGH), Project(IDEAS, null)] });

        IRenderedComponent<PortfolioPage> page = Show($"?{PortfolioLink.VIEW_QUERY}={PortfolioLink.TIMELINE_VIEW}&{PortfolioLink.GROUP_BY_QUERY}={RISK}");

        foreach (string part in (string[])["#timeline-grid", ".timeline-canvas"])
        {
            Assert.Equal(["عالية 2", $"{noValue} 1"], page.FindAll($"{part} .task-group-title").Select(Words));
            Assert.Equal([true, false, false, true, false], page.FindAll($"{part} .timeline-body > .timeline-row").Select(row => row.ClassList.Contains("is-section")));
        }

        Assert.Contains("--timeline-rows: 5;", page.Find(".timeline-scroll").GetAttribute("style"), StringComparison.Ordinal);
        Assert.NotEmpty(page.FindAll("#display-button"));
        AssertFitsAPhone(page);
    }

    private static PortfolioFieldAnswer Risk(long? optionId) => new(RISK, null, null, optionId);

    private static PortfolioProjectRow Project(long id, long? optionId) =>
        DefaultServerAnswers.LAUNCH_ROW with { ItemId = 100 + id, ProjectId = id, Name = $"Project {id}", Values = optionId is null ? [] : [Risk(optionId)] };

    private static string Words(AngleSharp.Dom.IElement title) => string.Join(' ', title.Children.Select(part => part.TextContent.Trim()));

    private static IReadOnlyList<string> Titles(IRenderedComponent<PortfolioPage> page) => page.FindAll(".task-group-title").Select(Words).ToList();

    /// <summary>Each group's key with the ids of the projects and nested portfolios under it.</summary>
    private static IReadOnlyList<string> Groups(IRenderedComponent<PortfolioPage> page) =>
        page.FindAll("tbody[data-group]").Select(group => $"{group.GetAttribute("data-group")}: {string.Join(' ', group.QuerySelectorAll("tr[data-drag-id]").Select(row => row.Id!.Split('-')[^1]))}").ToList();

    private void Keep(object? sender, string text) => _said.Add(text);

    private IReadOnlyList<MovePortfolioItemForm> Moves() => Server.Sent<IPortfolioService, MovePortfolioItemForm>(service => service.MoveItemAsync(default!, default));

    private IReadOnlyList<PortfolioGroupingForm> Saved() => Server.Sent<IPortfolioService, PortfolioGroupingForm>(service => service.SetGroupingAsync(default!, default));

    private void Answer(PortfolioDetail detail) => Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IRenderedComponent<PortfolioPage> ShowGrouped() => Show($"?{PortfolioLink.GROUP_BY_QUERY}={RISK}");

    private IRenderedComponent<PortfolioPage> Show(string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(PortfolioLink.PathOf(DefaultServerAnswers.ROADMAP) + query);
        return Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));
    }
}
