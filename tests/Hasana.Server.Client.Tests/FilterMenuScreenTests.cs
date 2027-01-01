using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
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
        _text = FilterAddress.Write(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = ["ToDo"] }, Assigned("4")] });
        IRenderedComponent<FilterChips> chips = Render<FilterChips>(parameters => parameters.Add(shown => shown.ProjectId, PROJECT).Add(shown => shown.Text, _text).Add(shown => shown.TextChanged, text => _text = text));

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

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private static IReadOnlyList<string> Values(IRenderedComponent<FilterBuilder> menu) => menu.FindAll("#filter-new-values-options button").Select(value => value.TextContent.Trim()).ToList();

    private static IReadOnlyList<string> Found(IRenderedComponent<FilterBuilder> menu) =>
        menu.FindAll("#filter-found-options button").Select(line => Plain(line.GetAttribute("aria-label") ?? line.TextContent)).ToList();

    private FilterGroup? Written() => FilterAddress.Read(_text);

    private IRenderedComponent<FilterBuilder> Show(params FilterCondition[] conditions)
    {
        _text = conditions.Length == 0 ? null : FilterAddress.Write(new FilterGroup { Conditions = [.. conditions] });
        return Render<FilterBuilder>(parameters => parameters.Add(menu => menu.ProjectId, PROJECT).Add(menu => menu.Text, _text).Add(menu => menu.TextChanged, text => _text = text));
    }
}
