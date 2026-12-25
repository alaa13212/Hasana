using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The Tasks | Projects switch, its chip and the project conditions' chips and suggestions.</summary>
public sealed class ProjectFilterScreenTests : LocalisedContextBase
{
    private static readonly FilterChoices CHOICES = new(
        [new PersonSummary(7, "Sara Nasser", "sara@alnoor.example")],
        [new FilterChoice(3, "Art")],
        [new FilterChoice(5, "Spring release")],
        [],
        [],
        [],
        []);

    private readonly FakeTimeProvider _clock = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    private SearchQuery Address => SearchAddress.Read(new Uri(Navigation.Uri).Query);

    public ProjectFilterScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES);
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([]));
    }

    [Theory]
    [InlineData("en", "Search for", "Tasks", "Projects", "Kind", "No projects match this filter.")]
    [InlineData("ar", "ابحث عن", "المهام", "المشاريع", "النوع", "لا توجد مشاريع تطابق عامل التصفية.")]
    public void The_search_page_builder_switches_to_projects_and_offers_only_project_conditions(
        string code, string label, string tasks, string projects, string kind, string empty)
    {
        UseLanguage(code);
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-builder-toggle").Click();
        Assert.Equal(label, page.Find("#filter-of").GetAttribute("aria-label"));
        Assert.Equal((tasks, "True"), (page.Find($"#filter-of-{FilterOf.Tasks}").GetAttribute("aria-label"), page.Find($"#filter-of-{FilterOf.Tasks}").HasAttribute("checked").ToString()));
        page.Find($"#filter-of-{FilterOf.Projects}").Change(true);

        page.WaitForAssertion(() => Assert.Equal(FilterOf.Projects, Address.Where!.Of));
        Assert.Equal(projects, page.Find($"#filter-of-{FilterOf.Projects}").GetAttribute("aria-label"));
        page.Find("#filter-add").Click();
        Assert.Equal(kind, page.Find("#filter-0-field option:checked").TextContent);
        Assert.Equal(FilterFields.FieldsOf(FilterOf.Projects).Count, page.FindAll("#filter-0-field option").Count);
        page.WaitForAssertion(() => Assert.Equal(empty, page.Find("#search-empty").TextContent.Trim()));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Switching_back_to_tasks_clears_the_project_conditions()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(Projects(new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }))));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#filter-builder-toggle").Click();
        page.Find($"#filter-of-{FilterOf.Tasks}").Change(true);

        page.WaitForAssertion(() => Assert.Null(Address.Where));
    }

    [Fact]
    public void The_ready_made_filters_of_tasks_hide_while_the_search_lists_projects()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(Projects(new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }))));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Empty(page.FindAll("#ready-filters"));
        page.Find("#filter-builder-toggle").Click();
        page.Find($"#filter-of-{FilterOf.Tasks}").Change(true);

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#ready-filters")));
    }

    [Fact]
    public void The_builder_under_the_search_box_has_no_switch()
    {
        UseLanguage("en");
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Click();

        Assert.NotEmpty(box.FindAll("#search-panel"));
        Assert.Empty(box.FindAll("#search-filter-of"));
    }

    [Theory]
    [InlineData("en", "find:", "Tasks", "Projects", "Late")]
    [InlineData("ar", "البحث:", "المهام", "المشاريع", "متأخر")]
    public void Typing_find_switches_to_projects_and_is_then_suggests_the_project_states(string code, string typed, string tasks, string projects, string late)
    {
        UseLanguage(code);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input(typed);
        box.WaitForAssertion(() => Assert.Equal([tasks, projects], box.FindAll("#search-suggestions button").Select(button => button.TextContent.Trim())));
        box.Find("#search-suggestion-1").Click();

        box.WaitForAssertion(() => Assert.Equal(projects, box.Find("#search-chip-switch").TextContent));
        Assert.Equal(FilterOf.Projects, Address.Where!.Of);
        box.Find("#search-box").Input("is:late ");
        _clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.Equal(late, box.Find(".search-chip-filter").TextContent));
        Assert.Equal(FilterField.ProjectLate, Assert.Single(Address.Where!.Conditions).Field);
        AssertFitsAPhone(box);
    }

    [Theory]
    [InlineData("en", "Open", "Status: None yet", "Kind: Backlog")]
    [InlineData("ar", "مفتوح", "الحالة: لا يوجد بعد", "النوع: قائمة الأعمال المؤجلة")]
    public void Project_conditions_show_as_chips_and_taking_the_switch_off_clears_them(string code, string open, string status, string kind)
    {
        UseLanguage(code);
        Navigation.NavigateTo(SearchPage.ROUTE.WithFilter(FilterAddress.Write(Projects(
            new FilterCondition { Field = FilterField.ProjectCompleted, Operator = FilterOperator.Is, IsNo = true },
            new FilterCondition { Field = FilterField.ProjectStatus, Operator = FilterOperator.IsEmpty },
            new FilterCondition { Field = FilterField.ProjectKind, Operator = FilterOperator.Is, Values = ["Backlog"] }))));
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.WaitForAssertion(() => Assert.Equal([open, status, kind], box.FindAll(".search-chip-filter").Select(chip => chip.TextContent)));
        box.Find("#search-chip-switch").ParentElement!.ParentElement!.QuerySelector("button")!.Click();

        box.WaitForAssertion(() => Assert.Null(Address.Where));
        Assert.Empty(box.FindAll("#search-chip-switch"));
        Assert.Empty(box.FindAll(".search-chip-filter"));
    }

    private static FilterGroup Projects(params FilterCondition[] conditions) => new() { Of = FilterOf.Projects, Conditions = [.. conditions] };
}
