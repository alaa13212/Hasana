using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class FilterScreenTests : LocalisedContextBase
{
    private static readonly FilterChoices CHOICES = new(
        [new PersonSummary(7, "Sara Nasser", "sara@alnoor.example")],
        [new FilterChoice(3, "Art")],
        [new FilterChoice(5, "Spring release")],
        [],
        [new TagSummary(9, "Urgent", TagColour.Red)],
        [new FilterCustomField("Size", CustomFieldKind.Dropdown, ["Falcon", "Hawk"]), new FilterCustomField("Effort", CustomFieldKind.Duration, [])],
        [new FilterChoice(17, "Banner request")], null);

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public FilterScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Person, 7, "Sara Nasser")]));
    }

    [Theory]
    [InlineData("en", "Assigned to me", "In my team's intake", "Filter")]
    [InlineData("ar", "المسندة إليّ", "في طلبات فريقي", "تصفية")]
    public void The_empty_search_page_offers_quick_filters_and_every_field(string code, string mine, string intake, string button)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Equal((mine, intake), (page.Find("#quick-Mine").TextContent, page.Find("#quick-InMyTeamsIntake").TextContent));
        Assert.Equal(QuickFilter.OfSearch.Select(item => $"quick-{item.Key}"), page.FindAll("#quick-filters button").Select(quick => quick.Id));
        Assert.Equal(button, page.Find("#filter-button").TextContent.Trim());
        Assert.Equal("false", page.Find("#filter-button").GetAttribute("aria-expanded"));
        page.Find("#filter-button").Click();
        Assert.Equal(FilterFields.FieldsOf(FilterOf.Tasks).Count + 1, page.FindAll("#filter-field-options button").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Late")]
    [InlineData("ar", "متأخرة")]
    public void A_ready_made_filter_in_the_address_is_searched_for_without_words_and_shown_as_a_pressed_button(string code, string late)
    {
        UseLanguage(code);
        Navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        SearchForm sent = Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
        Assert.Equal(FilterField.Late, Assert.Single(sent.Where!.Conditions).Field);
        Assert.Equal((late, "true"), (page.Find("#quick-Late").TextContent, page.Find("#quick-Late").GetAttribute("aria-pressed")));
        Assert.Empty(page.FindAll("#filter-chips"));
        Assert.Single(page.FindAll("#search-empty"));
        Assert.Contains("filter-on", page.Find("#filter-button").ClassList);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Two_presses_pick_a_field_and_then_several_values_which_narrow_at_once()
    {
        UseLanguage("en");
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-button").Click();
        PickField(page, "Size");
        page.Find("#filter-new-values-Hawk").Click();

        FilterCondition size = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterField.CustomField, "Size", CustomFieldKind.Dropdown, FilterOperator.Is), (size.Field, size.CustomName, size.CustomKind!.Value, size.Operator));
        Assert.Equal(["Hawk"], size.Values);
        page.Find("#filter-new-values-Falcon").Click();
        Assert.Equal(["Hawk", "Falcon"], Assert.Single(Written()!.Conditions).Values);
        Assert.Equal(2, page.FindAll("#filter-new-values-options [aria-checked=true]").Count);
        Assert.Equal("Size: Hawk, Falcon", page.Find("#filter-chip-0-button").TextContent.Trim());

        page.Find("#filter-new-values-Hawk").Click();
        page.Find("#filter-new-values-Falcon").Click();

        Assert.Null(Query());
    }

    [Theory]
    [InlineData("en", "Expected deliverables", "Some missing", "All delivered")]
    [InlineData("ar", "المُخرَجات المطلوبة", "بعضها لم يُسلَّم", "سُلِّمت كلها")]
    public void What_is_expected_is_asked_for_as_some_missing_or_all_delivered(string code, string field, string missing, string delivered)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();
        PickField(page, field);
        Assert.Equal([missing, delivered], page.FindAll("#filter-new-values-options [role=checkbox]").Select(option => option.TextContent.Trim()));

        page.Find("#filter-new-values-SomeMissing").Click();

        FilterCondition asked = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterField.ExpectedDeliverables, FilterOperator.Is, nameof(ExpectedOutcome.SomeMissing)), (asked.Field, asked.Operator, Assert.Single(asked.Values)));
        Assert.Equal($"{field}: {missing}", Plain(page.Find("#filter-chip-0-button").TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "1h 30m", "Write hours and minutes, such as 1h 30m, 1.5h or 90m.")]
    [InlineData("ar", "1 س 30 د", "اكتب الساعات والدقائق، مثل 1 س 30 د أو 1.5 س أو 90 د.")]
    public void A_duration_is_typed_as_hours_and_minutes_and_one_that_cannot_be_read_says_so(string code, string shown, string unreadable)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();
        PickField(page, "Effort");

        page.Find("#filter-new input[type=text]").Input("soon");
        page.Find("#filter-new input[type=text]").Change("soon");
        Assert.Equal(unreadable, page.Find("#filter-new [role=alert]").TextContent);
        Assert.Null(Query());
        page.Find("#filter-new input[type=text]").Input("1.5h");
        page.Find("#filter-new input[type=text]").Change("1.5h");

        FilterCondition effort = Assert.Single(Written()!.Conditions);
        Assert.Equal(("Effort", CustomFieldKind.Duration), (effort.CustomName, effort.CustomKind!.Value));
        Assert.Equal(["5400"], effort.Values);
        Assert.Contains(shown, Plain(page.Find("#filter-chip-0-button").TextContent), StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Such as 1h 30m", "Write hours and minutes, such as 1h 30m, 1.5h or 90m.")]
    [InlineData("ar", "مثل 1 س 30 د", "اكتب الساعات والدقائق، مثل 1 س 30 د أو 1.5 س أو 90 د.")]
    public void The_editor_keeps_a_duration_until_another_can_be_read_and_drops_it_when_emptied(string code, string example, string unreadable)
    {
        UseLanguage(code);
        FilterCondition effort = new() { Field = FilterField.CustomField, CustomName = "Effort", CustomKind = CustomFieldKind.Duration, Operator = FilterOperator.AtLeast, Values = ["3600"] };
        IRenderedComponent<FilterValueEditor> editor = Render<FilterValueEditor>(parameters => parameters.Add(value => value.Id, "one").Add(value => value.Condition, effort)
            .Add(value => value.Setup, new FilterEditorSetup(CHOICES, false)));

        Assert.Equal(example, editor.Find("#one-value").GetAttribute("placeholder"));
        editor.Find("#one-value").Change("soon");
        Assert.Equal(unreadable, editor.Find("[role=alert]").TextContent);
        Assert.Equal(["3600"], effort.Values);
        editor.Find("#one-value").Change("1.5h");
        Assert.Empty(editor.FindAll("[role=alert]"));
        Assert.Equal(["5400"], effort.Values);
        editor.Find("#one-value").Change(string.Empty);
        Assert.Empty(effort.Values);
        AssertFitsAPhone(editor);
    }

    [Fact]
    public void Picking_a_field_again_goes_on_with_its_condition()
    {
        IRenderedComponent<SearchPage> page = ShowFiltered(Status(WorkStatus.ToDo));

        page.Find("#filter-button").Click();
        page.Find("#filter-field-Status").Click();
        page.Find($"#filter-new-values-{WorkStatus.InProgress}").Click();
        Assert.Equal([nameof(WorkStatus.ToDo), nameof(WorkStatus.InProgress)], Assert.Single(Written()!.Conditions).Values);
    }

    [Fact]
    public void The_keyboard_alone_finds_a_value_by_its_name_from_the_first_box_and_puts_it_on()
    {
        UseLanguage("en");
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();

        page.Find("#filter-field-search").Input("sara");
        Assert.Equal("Assignee: Sara Nasser", Plain(page.Find("#filter-found-options button").GetAttribute("aria-label")!));
        page.Find("#filter-field-search").KeyDown("Enter");

        FilterCondition assignee = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterField.Assignee, "7"), (assignee.Field, Assert.Single(assignee.Values)));
        Assert.Equal("true", page.Find("#filter-button").GetAttribute("aria-expanded"));
        Assert.Equal(string.Empty, page.Find("#filter-field-search").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "overdue", "Late (excluding review wait): Yes", "late is true")]
    [InlineData("en", "nobody", "Assignee: Nobody", "assignee is nobody")]
    [InlineData("en", "assignee nobody", "Assignee: Nobody", "assignee is nobody")]
    [InlineData("en", "this week", "Due date: This week", "due date this week")]
    [InlineData("ar", "لا أحد", "المكلَّف: لا أحد", "assignee is nobody")]
    [InlineData("ar", "هذا الأسبوع", "تاريخ الاستحقاق: هذا الأسبوع", "due date this week")]
    public void Everyday_words_find_a_whole_condition(string code, string words, string offered, string expected)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();

        page.Find("#filter-field-search").Input(words);
        Assert.Equal(offered, Plain(page.Find("#filter-found-options button").GetAttribute("aria-label")!));
        page.Find("#filter-field-search").KeyDown("Enter");

        FilterCondition condition = Assert.Single(Written()!.Conditions);
        string written = condition switch
        {
            { Field: FilterField.Late } => "late is true",
            { Field: FilterField.Assignee, Operator: FilterOperator.Is, HasNone: true, Values.Count: 0 } => "assignee is nobody",
            { Field: FilterField.DueDate, Operator: FilterOperator.Is, Date.Kind: RelativeDay.ThisWeek } => "due date this week",
            _ => condition.Field.ToString(),
        };
        Assert.Equal(expected, written);
    }

    [Theory]
    [InlineData("en", "ArrowRight", "ArrowLeft")]
    [InlineData("ar", "ArrowLeft", "ArrowRight")]
    public void The_arrow_keys_open_the_fields_and_cross_to_the_values_and_back(string code, string towards, string back)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();

        page.Find("#filter-field-search").KeyDown("ArrowDown");
        Assert.Equal("filter-field-Assignee", Focused());
        page.Find("#filter-field-Assignee").KeyDown("ArrowDown");
        Assert.Equal(("filter-field-Status", "true"), (Focused(), page.Find("#filter-field-Status").GetAttribute("aria-current")));
        page.Find("#filter-field-Status").KeyDown(back);
        Assert.Equal("filter-field-Status", Focused());
        page.Find("#filter-field-Status").KeyDown(towards);
        Assert.Equal("filter-new-values-ToDo", Focused());
        page.Find("#filter-new-values-ToDo").KeyDown("ArrowDown");
        Assert.Equal("filter-new-values-InProgress", Focused());
        page.Find("#filter-new-values-InProgress").KeyDown(back);
        Assert.Equal("filter-field-Status", Focused());
        page.Find("#filter-field-Status").KeyDown("ArrowUp");
        page.Find("#filter-field-Assignee").KeyDown("ArrowUp");
        Assert.Equal("filter-field-search", Focused());
    }

    [Theory]
    [InlineData("en", "Name contains cape")]
    [InlineData("ar", "الاسم يحتوي على cape")]
    public void Words_that_name_no_field_become_a_condition_on_the_name(string code, string offered)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();
        page.Find("#filter-field-search").Input("cape");

        Assert.Equal(offered, Plain(page.Find("#filter-found-words").TextContent));
        page.Find("#filter-found-words").Click();

        FilterCondition name = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterField.Name, FilterOperator.Contains, "cape"), (name.Field, name.Operator, Assert.Single(name.Values)));
    }

    [Fact]
    public void A_chip_changes_its_condition_in_place_and_goes_with_its_last_value()
    {
        IRenderedComponent<SearchPage> page = ShowFiltered(Status(WorkStatus.ToDo), Assigned("7"));
        Assert.Equal(["Status: To do", "Assignee: Sara Nasser"], page.FindAll(".filter-chip-open").Select(chip => chip.TextContent.Trim()));

        page.Find("#filter-chip-0-button").Click();
        Assert.Empty(page.FindAll("#filter-chip-0-back"));
        page.Find($"#filter-chip-0-values-{WorkStatus.Done}").Click();
        Assert.Equal([nameof(WorkStatus.ToDo), nameof(WorkStatus.Done)], Written()!.Conditions[0].Values);
        page.Find("#filter-chip-0-operator-IsNot").Change(true);
        Assert.Equal(FilterOperator.IsNot, Written()!.Conditions[0].Operator);

        page.Find($"#filter-chip-0-values-{WorkStatus.ToDo}").Click();
        page.Find($"#filter-chip-0-values-{WorkStatus.Done}").Click();
        page.Find("#filter-chip-0-menu").TriggerEvent("onmenutoggle", new MenuToggleEventArgs { IsOpen = false });

        Assert.Equal(FilterField.Assignee, Assert.Single(Written()!.Conditions).Field);
    }

    [Fact]
    public void Chips_are_taken_off_one_at_a_time_or_together_and_say_whether_all_or_any_has_to_hold()
    {
        IRenderedComponent<SearchPage> page = ShowFiltered(Status(WorkStatus.ToDo), Assigned("7"));

        page.Find("#filter-match").Click();
        Assert.True(Written()!.IsAny);
        page.Find("#filter-chip-0-remove").Click();
        Assert.Equal(FilterField.Assignee, Assert.Single(Written()!.Conditions).Field);
        Assert.Equal("Remove Assignee: Sara Nasser", Plain(page.Find("#filter-chip-0-remove").GetAttribute("aria-label")!));
        page.Find("#filter-clear").Click();

        Assert.Null(Query());
        Assert.Empty(page.FindAll("#filter-chips"));
        Assert.Equal("filter-button", ((StubBrowserElements)Services.GetRequiredService<IBrowserElements>()).Focused[^1]);
    }

    [Fact]
    public void A_quick_filter_takes_one_press_keeps_the_other_conditions_and_replaces_one_on_its_own_field()
    {
        IRenderedComponent<SearchPage> page = ShowFiltered(Status(WorkStatus.ToDo), Assigned("7"));

        page.Find("#quick-Mine").Click();

        Assert.Equal([FilterField.Status, FilterField.Assignee], Written()!.Conditions.Select(condition => condition.Field));
        Assert.Equal([FilterValues.ME], Written()!.Conditions[1].Values);
        Assert.Equal("true", page.Find("#quick-Mine").GetAttribute("aria-pressed"));
        Assert.Equal("Status: To do", Assert.Single(page.FindAll(".filter-chip-open")).TextContent.Trim());
        page.Find("#quick-Mine").Click();
        Assert.Equal(FilterField.Status, Assert.Single(Written()!.Conditions).Field);
    }

    [Fact]
    public void A_date_is_picked_from_periods_or_by_a_number_of_days()
    {
        UseLanguage("en");
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();
        page.Find("#filter-field-DueDate").Click();

        page.Find($"#filter-new-values-{RelativeDay.NextWeek}").Click();
        Assert.Equal(RelativeDay.NextWeek, Assert.Single(Written()!.Conditions).Date!.Kind);
        page.Find($"#filter-new-values-{RelativeDay.NextDays}-count").Change("30");
        Assert.Equal((RelativeDay.NextDays, 30), (Assert.Single(Written()!.Conditions).Date!.Kind, Written()!.Conditions[0].Date!.Count));
        page.Find("#filter-new-values--none").Click();
        Assert.Equal((FilterOperator.IsEmpty, null), (Assert.Single(Written()!.Conditions).Operator, Written()!.Conditions[0].Date));
        Assert.Equal("No date", page.Find("#filter-field-DueDate .filter-option-asked").TextContent.Trim('\u2068', '\u2069'));

        page.Find("#filter-field-search").Input("due 10");
        page.Find($"#filter-found-DueDate-{RelativeDay.DaysAhead}-10").Click();

        FilterCondition due = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterOperator.Is, RelativeDay.DaysAhead, 10), (due.Operator, due.Date!.Kind, due.Date.Count));
    }

    [Fact]
    public void Groups_are_made_in_the_advanced_filter_and_show_as_one_chip()
    {
        UseLanguage("en");
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-button").Click();
        page.Find("#filter-advanced").Click();
        page.Find("#filter-group-add").Click();
        page.Find("#filter-group-0-field").Change(page.FindAll("#filter-group-0-field option").Single(option => option.TextContent == "Milestone").GetAttribute("value"));
        page.Find("#filter-group-add-group").Click();

        Assert.Single(Written()!.Conditions);
        Assert.True(Assert.Single(Written()!.Groups).IsAny);
        Assert.Single(page.FindAll("#filter-chip-group-0-button"));
        page.Find("#filter-chip-group-0-remove").Click();
        Assert.Empty(Written()!.Groups);
    }

    [Theory]
    [InlineData("en", "Form", "None", "is", "is not")]
    [InlineData("ar", "النموذج", "بلا نموذج", "هو", "ليس")]
    public void The_menu_offers_the_form_a_task_came_through_and_none(string code, string field, string none, params string[] operators)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-button").Click();
        PickField(page, field);
        Assert.Equal(operators, page.FindAll("#filter-new-operator input").Select(option => option.GetAttribute("aria-label")!));
        Assert.Equal([none, "Banner request"], page.FindAll("#filter-new-values-options [role=checkbox]").Select(option => option.TextContent.Trim()));
        page.Find("#filter-new-values-17").Click();

        FilterCondition form = Assert.Single(Written()!.Conditions);
        Assert.Equal((FilterField.Form, FilterOperator.Is), (form.Field, form.Operator));
        Assert.Equal(["17"], form.Values);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This filter can't be read. Clear it, or start a new search.")]
    [InlineData("ar", "تعذّرت قراءة عامل التصفية. امسحه أو ابدأ بحثًا جديدًا.")]
    public void An_unreadable_filter_on_Search_says_to_clear_it_and_finds_nothing(string code, string message)
    {
        UseLanguage(code);
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchPage.ROUTE.WithFilter("{nonsense"));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Equal(message, page.Find("#filter-unreadable").TextContent);
        Assert.Empty(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
        AssertFitsAPhone(page);
        page.Find("#filter-clear").Click();
        Assert.Empty(page.FindAll("#filter-unreadable"));
    }

    [Theory]
    [InlineData("en", "This filter can't be read, so everything is shown.")]
    [InlineData("ar", "تعذّرت قراءة عامل التصفية، لذا يُعرض كل شيء.")]
    public void An_unreadable_filter_on_a_page_that_ignores_it_says_everything_is_shown(string code, string message)
    {
        UseLanguage(code);

        IRenderedComponent<FilterBar> bar = Render<FilterBar>(parameters => parameters.Add(shown => shown.Text, "{nonsense"));

        Assert.Equal(message, bar.Find("#filter-unreadable").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_filtered_My_Tasks_asks_for_the_filter_takes_no_dragging_and_hides_the_groups_without_a_match(string code)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks(
            [
                MyTaskLists.Group(new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0), null, true)),
                MyTaskLists.Group() with { SectionId = 5, Name = "Later" },
                MyTaskLists.Group() with { SectionId = 6, Name = "Someday", WaitingOnOthers = [new MyTaskRow(new TaskRow(12, "Judge the walk", WorkStatus.ToDo, 0), null, true)] },
            ]));
        Services.GetRequiredService<NavigationManager>().NavigateTo(MyTasksPage.ROUTE.WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<MyTasksPage> page = Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, new SignedInPerson(1, "Huda", false, HasLetterShortcuts: true))
            .AddChildContent<MyTasksPage>()).FindComponent<MyTasksPage>();

        MyTasksQuery sent = Assert.Single(Server.Sent<IMyWorkService, MyTasksQuery>(service => service.GetMyTasksAsync(default!, default)));
        Assert.NotNull(sent.Where);
        Assert.Empty(page.FindAll("[data-drag-handle]"));
        Assert.Equal(code == "ar" ? "امسح عامل التصفية لإعادة الترتيب." : "Clear the filter to reorder.", page.Find("#reorder-hint").TextContent.Trim());
        Assert.Contains("filter=", page.Find("#my-task-11 a.row-link").GetAttribute("href"));
        Assert.Equal(["my-recently-assigned", "my-section-6"], page.FindAll(".task-section").Select(section => section.Id));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Clicking_the_search_box_shows_where_to_start_and_Escape_closes_it(string code)
    {
        UseLanguage(code);
        string before = Navigation.Uri;
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Click();

        Assert.Equal(before, Navigation.Uri);
        Assert.Equal(5, box.FindAll("#search-panel #ready-filters a").Count);
        Assert.NotEmpty(box.FindAll("#search-panel #search-examples a"));
        box.Find("#search-box").KeyDown("Escape");
        Assert.Empty(box.FindAll("#search-panel"));
        AssertFitsAPhone(box);
    }

    [Fact]
    public void A_retired_team_is_a_choice_only_of_a_filter_that_already_has_it()
    {
        UseLanguage("en");
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default),
            CHOICES with { Teams = [new FilterChoice(3, "Art"), new FilterChoice(4, "Film") { IsRetired = true }] });

        Assert.Equal(["Art", "My teams", "None"], Offered("3"));
        Assert.Equal(["Art", "Film", "My teams", "None"], Offered("4"));

        IReadOnlyList<string> Offered(string teamId)
        {
            FilterGroup filter = new() { Conditions = [new FilterCondition { Field = FilterField.AssigneeTeam, Operator = FilterOperator.Is, Values = [teamId] }] };
            Services.GetRequiredService<NavigationManager>().NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(filter)));
            IRenderedComponent<SearchPage> page = Render<SearchPage>();
            page.Find("#filter-chip-0-button").Click();
            return page.FindAll("#filter-chip-0-values-options [role=checkbox]").Select(choice => choice.TextContent.Trim()).Order(StringComparer.Ordinal).ToList();
        }
    }

    [Fact]
    public void Escape_in_the_calendar_of_a_chip_closes_it_and_leaves_the_chip_open()
    {
        IRenderedComponent<SearchPage> page = ShowFiltered(new FilterCondition
        {
            Field = FilterField.DueDate,
            Operator = FilterOperator.Is,
            Date = new FilterDate { Kind = RelativeDay.On, On = new DateOnly(2026, 12, 9) },
        });
        page.Find("#filter-chip-0-button").Click();
        page.Find("#filter-chip-0-values-span-from").Click();

        page.Find("[data-date][tabindex='0']").KeyDown("Escape");

        Assert.Empty(page.FindAll(".date-menu"));
        Assert.Equal("true", page.Find("#filter-chip-0-button").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void The_tasks_of_a_chip_are_searched_and_picked_right_in_it()
    {
        Server.Answer<ISearchService, SearchSuggestForm, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default),
            form => form.Text.Length == 0 ? [new SearchSuggestion(7, "Light the set"), new SearchSuggestion(8, "Cut the reel")] : [new SearchSuggestion(31, "Sew the cape")]);
        IRenderedComponent<SearchPage> page = ShowFiltered(new FilterCondition { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = ["8"] });

        page.Find("#filter-chip-0-button").Click();
        Assert.Equal(["8", "-none", "7"], page.FindAll("#filter-chip-0-tasks-options [role=option]").Select(option => option.Id!["filter-chip-0-tasks-".Length..]));
        Assert.Equal("true", page.Find("#filter-chip-0-tasks-8").GetAttribute("aria-selected"));
        page.Find("#filter-chip-0-tasks-search").Input("cape");
        page.Find("#filter-chip-0-tasks-31").Click();

        Assert.Equal(["8", "31"], Assert.IsType<FilterCondition>(Written()!.Conditions[0]).Values);
    }

    private IRenderedComponent<SearchPage> ShowFiltered(params FilterCondition[] conditions)
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(new FilterGroup { Conditions = [.. conditions] })));
        return Render<SearchPage>();
    }

    private string Focused() => ((StubBrowserElements)Services.GetRequiredService<IBrowserElements>()).Focused[^1];

    private static FilterCondition Status(WorkStatus status) => new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [status.ToString()] };

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static void PickField(IRenderedComponent<SearchPage> page, string name) =>
        page.FindAll("#filter-field-options button").Single(option => option.QuerySelector(".filter-option-words")!.TextContent == name).Click();

    /// <summary><paramref name="text" /> without the marks that keep its direction.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();

    private FilterGroup? Written() => FilterAddress.Read(Query());

    private string? Query() => System.Web.HttpUtility.ParseQueryString(new Uri(Navigation.Uri).Query)[FilterAddress.QUERY];
}
