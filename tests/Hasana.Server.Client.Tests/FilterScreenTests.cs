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
using Hasana.Server.Client.Tests.Extensions;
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
        [new FilterCustomField("Size", CustomFieldKind.Dropdown, ["Falcon", "Hawk"])],
        [new FilterChoice(17, "Banner request")]);

    public FilterScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
    }

    [Theory]
    [InlineData("en", "Waiting on me", "In my team's intake", "Filter", "All of these (AND)")]
    [InlineData("ar", "بانتظاري", "في وارد فريقي", "تصفية", "كلها معًا (و)")]
    public void The_search_page_offers_the_ready_made_filters_and_the_builder(string code, string waiting, string intake, string builder, string match)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Equal(waiting, page.Find($"#ready-{ReadyFilter.WaitingOnMe}").TextContent);
        Assert.Equal(intake, page.Find($"#ready-{ReadyFilter.InMyTeamsIntake}").TextContent);
        Assert.Equal(5, page.FindAll("#ready-filters a").Count);
        Assert.Equal(builder, page.Find("#filter-builder-toggle").TextContent.Trim());
        Assert.Empty(page.FindAll("#filter-builder-panel"));
        page.Find("#filter-builder-toggle").Click();
        page.Find("#filter-add-filter").Click();
        Assert.Equal(match, page.Find("#filter-match-False").GetAttribute("aria-label"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_ready_made_filter_in_the_address_is_searched_for_without_words_and_shown_in_the_builder(string code)
    {
        UseLanguage(code);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        SearchForm sent = Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
        Assert.Equal(FilterField.Late, Assert.Single(sent.Where!.Conditions).Field);
        Assert.Equal("true", page.Find($"#ready-{ReadyFilter.Late}").GetAttribute("aria-current"));
        Assert.Single(page.FindAll("#search-empty"));
        Assert.Empty(page.FindAll("#filter-0"));
        page.Find("#filter-builder-toggle").Click();
        Assert.Single(page.FindAll("#filter-0"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Changing_the_builder_writes_the_filter_into_the_address_where_it_is_read_back()
    {
        UseLanguage("en");
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-builder-toggle").Click();
        page.Find("#filter-add-filter").Click();
        page.Find("#filter-0-field").Change(FieldIndex(page, "Size"));
        page.Find("#filter-0-values-button").Click();
        page.Find("#filter-0-values-Hawk").Change(true);
        FilterConditionRow row = page.FindComponent<FilterConditionRow>().Instance;
        page.Find("#filter-add-group").Click();
        Assert.Same(row, page.FindComponents<FilterConditionRow>()[0].Instance);

        FilterGroup written = FilterAddress.Read(Query(navigation))!;
        FilterCondition size = Assert.Single(written.Conditions);
        Assert.Equal((FilterField.CustomField, "Size", CustomFieldKind.Dropdown, FilterOperator.Is), (size.Field, size.CustomName, size.CustomKind!.Value, size.Operator));
        Assert.Equal(["Hawk"], size.Values);
        Assert.True(Assert.Single(written.Groups).IsAny);

        page.Find("#filter-clear").Click();

        Assert.Null(Query(navigation));
    }

    [Theory]
    [InlineData("en", "Form", "is", "is not", "is empty", "is not empty")]
    [InlineData("ar", "النموذج", "هو", "ليس", "فارغ", "غير فارغ")]
    public void The_builder_offers_the_form_a_task_came_through(string code, string field, params string[] operators)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-builder-toggle").Click();
        page.Find("#filter-add-filter").Click();
        page.Find("#filter-0-field").Change(FieldIndex(page, field));
        Assert.Equal(operators, page.FindAll("#filter-0-operator option").Select(option => option.TextContent.Trim()));
        page.Find("#filter-0-values-button").Click();
        Assert.Equal("Banner request", page.Find("#filter-0-values-menu").TextContent.Trim());
        page.Find("#filter-0-values-17").Change(true);

        FilterCondition form = Assert.Single(FilterAddress.Read(Query(Services.GetRequiredService<NavigationManager>()))!.Conditions);
        Assert.Equal((FilterField.Form, FilterOperator.Is), (form.Field, form.Operator));
        Assert.Equal(["17"], form.Values);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_address_that_holds_no_filter_says_so_and_filters_nothing()
    {
        UseLanguage("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchPage.ROUTE.WithFilter("{nonsense"));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Single(page.FindAll("#filter-unreadable"));
        Assert.Empty(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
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
    public void Clicking_the_search_box_opens_the_builder_under_it_and_its_results_are_shown_on_the_search_page(string code)
    {
        UseLanguage(code);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        string before = navigation.Uri;
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Click();

        Assert.Equal(before, navigation.Uri);
        Assert.Equal(5, box.FindAll("#search-panel #ready-filters a").Count);
        Assert.True(box.Find("#search-panel-apply").HasAttribute("disabled"));

        box.Find("#search-filter-add-filter").Click();
        box.Find("#search-filter-0-value").Change("cape");
        box.Find("#search-panel-apply").Click();

        Assert.Contains(SearchPage.ROUTE, navigation.Uri);
        Assert.Equal("cape", Assert.Single(FilterAddress.Read(Query(navigation))!.Conditions).Values.Single());
        Assert.Empty(box.FindAll("#search-panel"));
        box.Find("#search-box").Click();
        Assert.Empty(box.FindAll("#search-panel"));
    }

    [Fact]
    public void A_retired_team_is_a_choice_only_of_a_filter_that_already_has_it()
    {
        UseLanguage("en");
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default),
            CHOICES with { Teams = [new FilterChoice(3, "Art"), new FilterChoice(4, "Film") { IsRetired = true }] });

        Assert.Equal(["My teams", "Art"], Offered("3"));
        Assert.Equal(["My teams", "Art", "Film"], Offered("4"));

        IReadOnlyList<string> Offered(string teamId)
        {
            FilterGroup filter = new() { Conditions = [new FilterCondition { Field = FilterField.AssigneeTeam, Operator = FilterOperator.Is, Values = [teamId] }] };
            Services.GetRequiredService<NavigationManager>().NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(filter)));
            IRenderedComponent<SearchPage> page = Render<SearchPage>();
            page.Find("#filter-builder-toggle").Click();
            page.Find("#filter-0-values-button").Click();
            return page.FindAll("#filter-0-values-menu label").Select(choice => choice.TextContent.Trim()).ToList();
        }
    }

    [Fact]
    public void Escape_in_a_menu_of_the_panel_closes_the_menu_and_leaves_the_panel()
    {
        UseLanguage("en");
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        box.Find("#search-box").Click();
        box.Find("#search-filter-add-filter").Click();
        box.Find("#search-filter-0-field").Change(box.FindAll("#search-filter-0-field option").Single(option => option.TextContent == "Status").GetAttribute("value"));
        box.Find("#search-filter-0-values-button").Click();

        box.Find($"#search-filter-0-values-{WorkStatus.ToDo}").KeyDown("Escape");

        Assert.Empty(box.FindAll("#search-filter-0-values-menu"));
        Assert.Single(box.FindAll("#search-panel"));
    }

    [Fact]
    public void Escape_in_the_calendar_of_the_builder_closes_it_and_leaves_the_builder()
    {
        IRenderedComponent<SearchPage> page = ShowBuilder(new FilterCondition
        {
            Field = FilterField.DueDate,
            Operator = FilterOperator.Is,
            Date = new FilterDate { Kind = RelativeDay.On, On = new DateOnly(2026, 12, 9) },
        });
        page.Find("#filter-0-date").Click();

        page.Find("[data-date][tabindex='0']").KeyDown("Escape");

        Assert.Empty(page.FindAll(".date-menu"));
        Assert.Single(page.FindAll("#filter-builder-panel"));
    }

    [Fact]
    public void Escape_in_the_tasks_found_in_the_builder_closes_them_and_leaves_the_builder()
    {
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), [new SearchSuggestion(31, "Sew the cape")]);
        IRenderedComponent<SearchPage> page = ShowBuilder(new FilterCondition { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = ["7"] });
        page.SearchFor("filter-0-tasks-picker", "cape");
        Assert.Single(page.FindAll("#filter-0-tasks-picker-menu"));

        page.Find("#filter-0-tasks-picker-option-0").KeyDown("Escape");

        Assert.Empty(page.FindAll("#filter-0-tasks-picker-menu"));
        Assert.Single(page.FindAll("#filter-builder-panel"));
    }

    private IRenderedComponent<SearchPage> ShowBuilder(FilterCondition condition)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(new FilterGroup { Conditions = [condition] })));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.Find("#filter-builder-toggle").Click();
        return page;
    }

    private static string FieldIndex(IRenderedComponent<SearchPage> page, string name) =>
        page.FindAll("#filter-0-field option").Single(option => option.TextContent == name).GetAttribute("value")!;

    private static string? Query(NavigationManager navigation) =>
        System.Web.HttpUtility.ParseQueryString(new Uri(navigation.Uri).Query)[FilterAddress.QUERY];
}
