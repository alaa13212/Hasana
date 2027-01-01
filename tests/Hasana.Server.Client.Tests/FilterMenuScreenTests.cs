using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The Filter menu of a project: its fields beside the values of one, what typing finds, its foot, and the menu of a chip.</summary>
public sealed class FilterMenuScreenTests : LocalisedContextBase
{
    private const long PROJECT = 5;

    /// <summary>Huda and Sara have to do with the project; Omar and Omaima do not.</summary>
    private static readonly FilterChoices CHOICES = new(
        [new PersonSummary(1, "Huda", "huda@alnoor.example"), new PersonSummary(2, "Omaima", "omaima@alnoor.example"), new PersonSummary(3, "Omar", "omar@alnoor.example"), new PersonSummary(4, "Sara", "sara@alnoor.example")],
        [new FilterChoice(3, "Art")],
        [],
        [new FilterChoice(8, "Omar's corner")],
        [new TagSummary(9, "Urgent", TagColour.Red)],
        [new FilterCustomField("Size", CustomFieldKind.Dropdown, ["Falcon", "Hawk"])],
        [],
        [1, 4]);

    private string? _text;

    private StubBrowserElements Elements => (StubBrowserElements)Services.GetRequiredService<IBrowserElements>();

    public FilterMenuScreenTests() => Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES);

    [Theory]
    [InlineData("en", "Filter", "Common", "Custom fields", "People", "Dates", "Reviews", "Details")]
    [InlineData("ar", "تصفية", "الأكثر استخدامًا", "الحقول المخصصة", "الأشخاص", "التواريخ", "المراجعات", "التفاصيل")]
    public void The_menu_is_a_named_dialog_that_opens_on_the_first_field_beside_every_other(string code, string name, params string[] headings)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = Show();
        Assert.Empty(menu.FindAll("[role=dialog]"));

        menu.Find("#filter-button").Click();

        Assert.Equal(name, menu.Find("[role=dialog]").GetAttribute("aria-label"));
        Assert.Equal("dialog", menu.Find("#filter-button").GetAttribute("aria-haspopup"));
        Assert.Equal(headings, menu.FindAll("#filter-field-options .picker-group").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["Assignee", "Status", "DueDate", "Late", "Section", "Tag", "CustomField-Dropdown-Size"], menu.FindAll("#filter-field-options button").Take(7).Select(field => field.Id!["filter-field-".Length..]));
        Assert.Equal("filter-field-Assignee", menu.Find("#filter-field-options [aria-current=true]").Id);
        Assert.Single(menu.FindAll("#filter-new-values-options"));
        AssertFitsAPhone(menu);
    }

    [Theory]
    [InlineData("en", "Me", "Nobody", "Type a name to find anyone else.")]
    [InlineData("ar", "أنا", "لا أحد", "اكتب اسمًا للعثور على أي شخص آخر.")]
    public void People_of_the_project_are_listed_and_anyone_else_is_found_by_typing_and_then_stays(string code, string me, string nobody, string others)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = Show(Assigned("3"));
        menu.Find("#filter-button").Click();
        Assert.Equal([me, nobody, "Huda", "Omar", "Sara"], Values(menu));
        Assert.Equal(others, menu.Find("#filter-new-values-others").TextContent);

        menu.Find("#filter-field-search").Input("omai");
        menu.Find("#filter-field-search").KeyDown("Enter");
        menu.Find("#filter-new-values-3").Click();

        Assert.Equal(["2"], Assert.Single(Written()!.Conditions).Values);
        Assert.Equal([me, nobody, "Huda", "Omar", "Sara", "Omaima"], Values(menu));
        Assert.Empty(menu.FindAll("#filter-new-values-others"));
        AssertFitsAPhone(menu);
    }

    [Fact]
    public void Typing_finds_a_value_of_a_named_field_and_fields_and_a_name_and_Enter_never_takes_a_value_out()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();

        menu.Find("#filter-field-search").Input("omar");
        Assert.Equal(["Assignee: Omar", "Section: Omar's corner", "Name contains omar"], Found(menu));
        Assert.Equal(["Assignee", "Section"], menu.FindAll("#filter-found-options .picker-group").Select(heading => heading.TextContent.Trim()));
        menu.Find("#filter-field-search").Input("requester omar");
        Assert.Equal(["Requester: Omar", "Name contains requester omar"], Found(menu));
        menu.Find("#filter-field-search").KeyDown("Enter");
        menu.Find("#filter-field-search").Input("requester omar");
        Assert.Equal("true", menu.Find("#filter-found-Requester-3").GetAttribute("aria-checked"));
        menu.Find("#filter-field-search").KeyDown("Enter");
        Assert.Equal((FilterField.Requester, "3"), (Assert.Single(Written()!.Conditions).Field, Assert.Single(Written()!.Conditions[0].Values)));

        menu.Find("#filter-field-search").Input("requester omar");
        menu.Find("#filter-found-Requester-3").Click();
        Assert.Null(_text);
        Assert.Equal("requester omar", menu.Find("#filter-field-search").GetAttribute("value"));

        menu.Find("#filter-field-search").Input("size");
        Assert.Equal("Size", Found(menu)[0]);
        menu.Find("#filter-field-search").KeyDown("Enter");
        Assert.Equal(["No value", "Falcon", "Hawk"], Values(menu));
        Assert.Equal("filter-new-values--none", Elements.Focused[^1]);
    }

    [Theory]
    [InlineData("late no", true)]
    [InlineData("late", false)]
    public void Yes_or_no_is_found_by_the_name_of_its_field(string words, bool isNo)
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();

        menu.Find("#filter-field-search").Input(words);
        menu.Find("#filter-field-search").KeyDown("Enter");

        Assert.Equal((FilterField.Late, isNo), (Assert.Single(Written()!.Conditions).Field, Written()!.Conditions[0].IsNo));
    }

    [Fact]
    public void Escape_empties_the_box_before_it_closes_the_menu()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        Assert.Empty(menu.FindAll("[data-closes-on-escape]"));

        menu.Find("#filter-field-search").Input("omar");
        Assert.Single(menu.FindAll("[data-closes-on-escape]"));
        menu.Find("#filter-field-search").KeyDown("Escape");

        Assert.Equal(string.Empty, menu.Find("#filter-field-search").GetAttribute("value"));
        Assert.Empty(menu.FindAll("[data-closes-on-escape], #filter-found-options"));
    }

    [Theory]
    [InlineData("en", "To do, In progress", "No tasks match", "Show 0 tasks", "Clear all")]
    [InlineData("ar", "قيد الانتظار، قيد التنفيذ", "لا مهام مطابقة", "عرض 0 مهمة", "مسح الكل")]
    public void A_field_that_is_on_says_what_is_asked_and_the_foot_says_how_many_match_and_clears_all(string code, string asked, string none, string show, string clear)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Render(parameters => parameters.Add(builder => builder.Count, 0));
        menu.Find("#filter-button").Click();
        Assert.Empty(menu.FindAll("#filter-clear-all, #filter-new-clear"));
        menu.Find("#filter-field-Status").Click();
        menu.Find("#filter-new-values-ToDo").Click();
        menu.Find("#filter-new-values-InProgress").Click();

        Assert.Equal(asked.Split(['،', ',']).Length, Plain(menu.Find("#filter-field-Status .filter-option-asked").TextContent).Split(['،', ',']).Length);
        Assert.Equal((none, show), (menu.Find("#filter-count").TextContent, menu.Find("#filter-show").TextContent.Trim()));
        Assert.Equal(clear, menu.Find("#filter-clear-all").TextContent.Trim());
        menu.Find("#filter-clear-all").Click();

        Assert.Null(_text);
        Assert.Empty(menu.FindAll("#filter-field-options .filter-option-asked, [aria-checked=true]"));
        AssertFitsAPhone(menu);
    }

    [Theory]
    [InlineData("en", "Show tasks")]
    [InlineData("ar", "عرض المهام")]
    public void A_page_that_does_not_know_the_number_names_none(string code, string show)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();

        Assert.Equal((string.Empty, show), (menu.Find("#filter-count").TextContent, menu.Find("#filter-show").TextContent.Trim()));
        menu.Find("#filter-show").Click();

        Assert.Equal("false", menu.Find("#filter-button").GetAttribute("aria-expanded"));
        Assert.Equal("filter-button", Elements.Focused[^1]);
    }

    [Fact]
    public void Clear_takes_out_only_what_is_asked_of_the_open_field()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show(Assigned("3"), new FilterCondition { Field = FilterField.Milestone, Operator = FilterOperator.Is });
        menu.Find("#filter-button").Click();

        menu.Find("#filter-new-clear").Click();

        Assert.Equal(FilterField.Milestone, Assert.Single(Written()!.Conditions).Field);
        Assert.Empty(menu.FindAll("#filter-new-clear, #filter-new-values-options [aria-checked=true]"));
    }

    [Fact]
    public void The_choices_known_show_at_once_and_picking_does_not_wait_for_the_read()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        menu.Find("#filter-show").Click();
        TaskCompletionSource<FilterChoices> read = Server.Hold<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default));

        menu.Find("#filter-button").Click();
        menu.Find("#filter-new-values-4").Click();
        Assert.Equal(["4"], Assert.Single(Written()!.Conditions).Values);
        read.SetResult(CHOICES with { People = [new PersonSummary(5, "Adel", "adel@alnoor.example"), .. CHOICES.People], ProjectPersonIds = [1, 4, 5] });

        menu.WaitForAssertion(() => Assert.Equal(["Me", "Nobody", "Huda", "Sara", "Adel"], Values(menu)));
        Assert.Equal("true", menu.Find("#filter-new-values-4").GetAttribute("aria-checked"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_phone_shows_the_fields_and_then_the_values_with_a_way_back(string code)
    {
        UseLanguage(code);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements { IsPhone = true });
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        Assert.Equal("filter-field-Assignee", Elements.Focused[^1]);

        menu.Find("#filter-field-Status").Click();
        Assert.Single(menu.FindAll(".filter-sides.is-on-values"));
        Assert.Equal("filter-new-back", Elements.Focused[^1]);
        menu.Find("#filter-new-back").Click();

        Assert.Empty(menu.FindAll(".filter-sides.is-on-values"));
        Assert.Equal("filter-field-Status", Elements.Focused[^1]);
        AssertFitsAPhone(menu);
    }

    [Fact]
    public void The_advanced_filter_opens_in_the_menu_and_leads_back_to_the_fields()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show(Assigned("3"));
        menu.Find("#filter-button").Click();

        menu.Find("#filter-advanced").Click();
        Assert.Single(menu.FindAll("#filter-group-0-field"));
        menu.Find("#filter-group-0-remove").Click();
        menu.Find("#filter-advanced-back").Click();

        Assert.Null(_text);
        Assert.Empty(menu.FindAll("#filter-field-options .filter-option-asked"));
    }

    [Fact]
    public void A_chip_opens_its_own_field_with_a_box_only_for_a_long_list()
    {
        UseLanguage("en");
        IRenderedComponent<FilterChips> chips = ShowChips(Status("ToDo"), Assigned("4"));

        chips.Find("#filter-chip-0-button").Click();
        Assert.Equal("filter-chip-0-values-ToDo", Elements.Focused[^1]);
        Assert.Empty(chips.FindAll("#filter-field-options, #filter-chip-0-values-search"));
        Assert.Single(chips.FindAll("[role=dialog]"));

        chips.Find("#filter-chip-1-button").Click();
        Assert.Equal("filter-chip-1-values-search", Elements.Written[^1]);
        chips.Find("#filter-chip-1-values-search").Input("omar");
        chips.Find("#filter-chip-1-values-search").KeyDown("Enter");
        Assert.Equal(["4", "3"], Written()!.Conditions[1].Values);
        chips.Find("#filter-chip-1-clear").Click();
        Assert.Equal(FilterField.Status, Assert.Single(Written()!.Conditions).Field);
    }

    [Fact]
    public void A_chip_with_a_comparison_of_the_advanced_filter_opens_and_can_be_changed()
    {
        UseLanguage("en");
        _text = FilterAddress.Write(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Before, Date = new FilterDate { Kind = RelativeDay.ThisWeek } }] });
        IRenderedComponent<FilterChips> chips = Render<FilterChips>(parameters => parameters.Add(shown => shown.Text, _text).Add(shown => shown.TextChanged, text => _text = text));
        chips.Find("#filter-chip-0-button").Click();

        chips.Find($"#filter-chip-0-values-{RelativeDay.NextWeek}").Click();
        Assert.Equal((FilterOperator.Before, RelativeDay.NextWeek), (Written()!.Conditions[0].Operator, Written()!.Conditions[0].Date!.Kind));
        chips.Find("#filter-chip-0-operator").Change("0");

        Assert.Equal(FilterOperator.Is, Written()!.Conditions[0].Operator);
        Assert.Single(chips.FindAll("#filter-chip-0-operator"));
    }

    [Fact]
    public void Any_stays_any_while_the_menu_is_open_however_few_conditions_are_left()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = ShowFilter(new FilterGroup { IsAny = true, Conditions = [Assigned("1"), Status("ToDo")] });
        menu.Find("#filter-button").Click();
        menu.Find("#filter-field-Status").Click();

        menu.Find("#filter-new-values-ToDo").Click();
        menu.Find("#filter-new-values-Done").Click();
        Assert.Equal((true, 2), (Written()!.IsAny, Written()!.Conditions.Count));

        menu.Find("#filter-new-values-Done").Click();
        menu.Find("#filter-field-Assignee").Click();
        menu.Find("#filter-new-values-1").Click();
        Assert.Null(_text);
        menu.Find("#filter-new-values-1").Click();
        menu.Find("#filter-field-Status").Click();
        menu.Find("#filter-new-values-Done").Click();
        Assert.Equal((true, 2), (Written()!.IsAny, Written()!.Conditions.Count));

        menu.Find("#filter-clear-all").Click();
        menu.Find("#filter-new-values-Done").Click();
        menu.Find("#filter-field-Assignee").Click();
        menu.Find("#filter-new-values-1").Click();
        Assert.Equal((false, 2), (Written()!.IsAny, Written()!.Conditions.Count));
    }

    [Fact]
    public void Any_picked_in_the_advanced_filter_holds_for_what_is_picked_afterwards()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show(Assigned("1"));
        menu.Find("#filter-button").Click();
        menu.Find("#filter-advanced").Click();
        menu.FindAll("#filter-group-match input")[1].Change(true);
        menu.Find("#filter-advanced-back").Click();

        menu.Find("#filter-field-Status").Click();
        menu.Find("#filter-new-values-Done").Click();

        Assert.Equal((true, 2), (Written()!.IsAny, Written()!.Conditions.Count));
    }

    [Fact]
    public void Typing_finds_the_values_of_the_open_field_first_and_picking_keeps_their_order()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        menu.Find("#filter-field-Requester").Click();
        Assert.Single(menu.FindAll("#filter-new-values-others"));

        menu.Find("#filter-field-search").Input("omar");
        string[] found = ["Requester: Omar", "Assignee: Omar", "Section: Omar's corner", "Name contains omar"];
        Assert.Equal(found, Found(menu));
        menu.Find("#filter-found-Section-8").Click();
        Assert.Equal(found, Found(menu));
        menu.Find("#filter-field-search").KeyDown("Enter");

        Assert.Equal([FilterField.Section, FilterField.Requester], Written()!.Conditions.Select(condition => condition.Field));
    }

    [Theory]
    [InlineData("en", "3 results. Press Enter for Assignee: Omar.")]
    [InlineData("ar", "3 نتائج. اضغط Enter لأخذ المكلَّف: Omar.")]
    public void The_line_Enter_takes_is_marked_and_named_with_how_many_were_found(string code, string status)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        Assert.Equal(string.Empty, menu.Find("#filter-field-search-status").TextContent);
        Assert.Null(menu.Find("#filter-field-search").GetAttribute("aria-activedescendant"));

        menu.Find("#filter-field-search").Input("omar");

        Assert.Equal("filter-found-Assignee-3", Assert.Single(menu.FindAll(".is-highlighted")).Id);
        Assert.Equal(("filter-found-Assignee-3", "filter-found-options"),
            (menu.Find("#filter-field-search").GetAttribute("aria-activedescendant"), menu.Find("#filter-field-search").GetAttribute("aria-controls")));
        Assert.Equal(status, Plain(menu.Find("#filter-field-search-status").TextContent));
        menu.Find("#filter-field-search").Input("zzzz".PadRight(FilterRules.MAX_VALUE_LENGTH + 1, 'z'));
        Assert.Equal(string.Empty, menu.Find("#filter-field-search-status").TextContent);
        Assert.Empty(menu.FindAll(".is-highlighted"));
    }

    [Fact]
    public void Picking_values_keeps_the_menu_open_with_its_focus_and_the_lines_drawn()
    {
        UseLanguage("en");
        PersonSummary[] people = Enumerable.Range(1, 150).Select(id => new PersonSummary(id, $"Person {id:000}", string.Empty)).ToArray();
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES with { People = people, ProjectPersonIds = null });
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        menu.Find("#filter-new-values-more").Click();
        IReadOnlyList<string> values = Values(menu);
        int focused = Elements.Focused.Count;
        int written = Elements.Written.Count;

        menu.Find("#filter-new-values-100").Click();
        menu.Find("#filter-new-values-3").Click();

        Assert.Equal(["100", "3"], Assert.Single(Written()!.Conditions).Values);
        Assert.Equal(120, values.Count);
        Assert.Equal(values, Values(menu));
        Assert.Single(menu.FindAll("[role=dialog]"));
        Assert.Equal((focused, written, 0), (Elements.Focused.Count, Elements.Written.Count, Elements.Shown.Count));
    }

    [Fact]
    public void Escape_empties_the_box_of_a_chip_before_it_closes_the_menu()
    {
        UseLanguage("en");
        IRenderedComponent<FilterChips> chips = ShowChips(Assigned("4"));
        chips.Find("#filter-chip-0-button").Click();
        Assert.Empty(chips.FindAll("[data-closes-on-escape]"));

        chips.Find("#filter-chip-0-values-search").Input("omar");
        Assert.Single(chips.FindAll("[data-closes-on-escape]"));
        Assert.Equal("filter-chip-0-values-3", Assert.Single(chips.FindAll(".is-highlighted")).Id);
        chips.Find("#filter-chip-0-values-3").KeyDown("Escape");

        Assert.Equal(string.Empty, chips.Find("#filter-chip-0-values-search").GetAttribute("value"));
        Assert.Equal("filter-chip-0-values-search", Elements.Focused[^1]);
        Assert.Empty(chips.FindAll("[data-closes-on-escape], .is-highlighted"));
        Assert.Single(chips.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Escape_empties_the_search_for_related_tasks_before_it_closes_the_menu()
    {
        UseLanguage("en");
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), []);
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        menu.Find("#filter-field-RelatedTo").Click();
        Assert.Empty(menu.FindAll("[data-closes-on-escape]"));

        menu.Find("#filter-new-tasks-search").Input("rig");
        Assert.Single(menu.FindAll("[data-closes-on-escape]"));
        menu.Find("#filter-new-tasks-search").KeyDown("Escape");

        Assert.Equal(string.Empty, menu.Find("#filter-new-tasks-search").GetAttribute("value"));
        Assert.Empty(menu.FindAll("[data-closes-on-escape]"));
        Assert.Equal(string.Empty, Server.Sent<ISearchService, SearchSuggestForm>(service => service.SuggestAsync(default!, default))[^1].Text);
    }

    [Fact]
    public async Task A_key_leads_from_a_typed_value_back_to_its_field()
    {
        UseLanguage("en");
        StubKeyboard keyboard = new();
        Services.AddSingleton<IBrowserKeyboard>(keyboard);
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();
        Assert.Empty(keyboard.Edges);

        menu.Find("#filter-field-Name").Click();
        await menu.InvokeAsync(Assert.Single(keyboard.Edges));

        Assert.Equal("filter-field-Name", Elements.Focused[^1]);
        menu.Find("#filter-field-RoundCount").Click();
        menu.Find("#filter-field-RelatedTo").Click();
        Assert.Equal(3, keyboard.Edges.Count);
    }

    [Theory]
    [InlineData("en", KeyNames.ARROW_LEFT)]
    [InlineData("ar", KeyNames.ARROW_RIGHT)]
    public void The_key_back_is_the_arrow_against_the_reading_direction(string code, string key)
    {
        UseLanguage(code);
        BunitJSModuleInterop module = JSInterop.SetupModule("./js/keyboard.js");
        module.Mode = JSRuntimeMode.Loose;
        IRenderedComponent<FilterBuilder> menu = Show();
        menu.Find("#filter-button").Click();

        menu.Find("#filter-field-Name").Click();

        menu.WaitForAssertion(() => Assert.Equal(key, Assert.Single(module.Invocations["watchEdge"]).Arguments[1]));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_archived_project_is_offered_only_where_it_was_picked_and_can_be_taken_out_alone(string code)
    {
        UseLanguage(code);
        FilterChoice[] projects = [new FilterChoice(20, "Old launch") { IsArchived = true }, new FilterChoice(21, "Older launch") { IsArchived = true }, new FilterChoice(22, "Spring release")];
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES with { Projects = projects, ProjectPersonIds = null });
        _text = FilterAddress.Write(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = ["20", "22"] }] });
        IRenderedComponent<FilterBuilder> menu = Render<FilterBuilder>(parameters => parameters.Add(shown => shown.Text, _text).Add(shown => shown.TextChanged, text => _text = text));
        menu.Find("#filter-button").Click();
        Assert.Contains("Old launch", menu.Find("#filter-field-Project .filter-option-asked").TextContent, StringComparison.Ordinal);

        menu.Find("#filter-field-Project").Click();
        Assert.Equal(["Old launch", "Spring release"], Values(menu).Skip(1));
        Assert.Equal("true", menu.Find("#filter-new-values-20").GetAttribute("aria-checked"));
        menu.Find("#filter-new-values-20").Click();

        Assert.Equal(["22"], Assert.Single(Written()!.Conditions).Values);
        Assert.Equal("false", menu.Find("#filter-new-values-20").GetAttribute("aria-checked"));
        AssertFitsAPhone(menu);
    }

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static FilterCondition Status(string status) => new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [status] };

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private static IReadOnlyList<string> Values(IRenderedComponent<FilterBuilder> menu) => menu.FindAll("#filter-new-values-options button").Select(value => value.TextContent.Trim()).ToList();

    private static IReadOnlyList<string> Found(IRenderedComponent<FilterBuilder> menu) =>
        menu.FindAll("#filter-found-options button").Select(line => Plain(line.GetAttribute("aria-label") ?? line.TextContent)).ToList();

    private FilterGroup? Written() => FilterAddress.Read(_text);

    private IRenderedComponent<FilterBuilder> Show(params FilterCondition[] conditions) => ShowFilter(new FilterGroup { Conditions = [.. conditions] });

    private IRenderedComponent<FilterBuilder> ShowFilter(FilterGroup filter)
    {
        _text = FilterAddress.Write(filter);
        return Render<FilterBuilder>(parameters => parameters.Add(menu => menu.ProjectId, PROJECT).Add(menu => menu.Text, _text).Add(menu => menu.TextChanged, text => _text = text));
    }

    private IRenderedComponent<FilterChips> ShowChips(params FilterCondition[] conditions)
    {
        _text = FilterAddress.Write(new FilterGroup { Conditions = [.. conditions] });
        return Render<FilterChips>(parameters => parameters.Add(shown => shown.ProjectId, PROJECT).Add(shown => shown.Text, _text).Add(shown => shown.TextChanged, text => _text = text));
    }

    /// <summary>An <see cref="IBrowserKeyboard" /> that records what runs when a caret is at the edge of its box.</summary>
    private sealed class StubKeyboard : IBrowserKeyboard, IAsyncDisposable
    {
        public List<Func<Task>> Edges { get; } = [];

        public Task<IAsyncDisposable> PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys) => Task.FromResult<IAsyncDisposable>(this);

        public Task<IAsyncDisposable> WatchEdgeAsync(ElementReference element, Func<Task> left)
        {
            Edges.Add(left);
            return Task.FromResult<IAsyncDisposable>(this);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
