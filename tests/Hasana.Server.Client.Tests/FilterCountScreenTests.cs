using System.Linq.Expressions;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The number of tasks in the Filter menu of each page that reads its tasks by the filter.</summary>
public sealed class FilterCountScreenTests : LocalisedContextBase
{
    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public FilterCountScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        Server.Answer<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default), new PersonDetail(7, "Sara Nasser", false, [], [], []));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public Task A_project_names_the_number_only_for_the_filter_that_is_set(string code) =>
        AssertCountsAsync(code, new CountedPage<ProjectPage, IProjectService, ProjectDetail>($"/projects/{DefaultServerAnswers.LAUNCH}", service => service.GetProjectAsync(new ProjectQuery { ProjectId = DefaultServerAnswers.LAUNCH }, default)) { Show = parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH) });

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public Task My_Tasks_names_the_number_only_for_the_filter_that_is_set(string code) =>
        AssertCountsAsync(code, new CountedPage<MyTasksPage, IMyWorkService, MyTasks>(MyTasksPage.ROUTE, service => service.GetMyTasksAsync(default!, default)));

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public Task A_person_names_the_number_only_for_the_filter_that_is_set(string code) =>
        AssertCountsAsync(code, new CountedPage<PersonPage, IPersonPageService, PersonDetail>("/people/7", service => service.GetPageAsync(default!, default)) { Show = parameters => parameters.Add(page => page.PersonId, 7) });

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public Task An_Intake_names_the_number_only_for_the_filter_that_is_set(string code) =>
        AssertCountsAsync(code, new CountedPage<IntakePage, IIntakeService, IReadOnlyList<IntakeGroup>>("/teams/1/intake", service => service.GetIntakeAsync(new IntakeQuery { TeamId = 1 }, default)) { Show = parameters => parameters.Add(page => page.TeamId, 1) });

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public Task A_search_names_the_number_only_for_the_filter_that_is_set(string code) =>
        AssertCountsAsync(code, new CountedPage<SearchPage, ISearchService, SearchResults>(SearchPage.ROUTE, service => service.SearchAsync(default!, default)));

    /// <summary>Opens the menu of a page, sets other filters, and looks for a number once the tasks are read, while others are and after that failed.</summary>
    private async Task AssertCountsAsync<TPage, TService, TResult>(string code, CountedPage<TPage, TService, TResult> counted)
        where TPage : IComponent where TService : class
    {
        UseLanguage(code);
        (string address, Expression<Func<TService, Task<TResult>>> read) = counted;
        string unnumbered = code == "ar" ? "عرض المهام" : "Show tasks";
        TResult answer = await read.Compile()(Services.GetRequiredService<TService>());
        Navigation.NavigateTo(Filtered(address, WorkStatus.ToDo));
        IRenderedComponent<TPage> page = Render(counted.Show);
        await page.WaitForElement("#filter-button").ClickAsync();
        page.WaitForAssertion(() => AssertNumbered(page, unnumbered));

        TaskCompletionSource<TResult> held = Server.Hold(read);
        await page.InvokeAsync(() => Navigation.NavigateTo(Filtered(address, WorkStatus.Done)));
        page.WaitForAssertion(() => AssertUnnumbered(page, unnumbered));
        held.SetResult(answer);
        page.WaitForAssertion(() => AssertNumbered(page, unnumbered));

        Server.Refuse(read, Refusal.NoConnection);
        await page.InvokeAsync(() => Navigation.NavigateTo(Filtered(address, WorkStatus.InProgress)));
        page.WaitForAssertion(() => AssertUnnumbered(page, unnumbered));
        page.Render();
        AssertUnnumbered(page, unnumbered);
    }

    private static string Filtered(string address, WorkStatus status) =>
        address.WithFilter(FilterAddress.Write(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [status.ToString()] }] }));

    private static void AssertNumbered<TPage>(IRenderedComponent<TPage> page, string unnumbered) where TPage : IComponent
    {
        Assert.NotEqual(unnumbered, page.Find("#filter-show").TextContent.Trim());
        Assert.NotEmpty(page.Find("#filter-count").TextContent);
    }

    private static void AssertUnnumbered<TPage>(IRenderedComponent<TPage> page, string unnumbered) where TPage : IComponent =>
        Assert.Equal((unnumbered, string.Empty), (page.Find("#filter-show").TextContent.Trim(), page.Find("#filter-count").TextContent));

    /// <summary>A page with the Filter menu, at its address without a filter, and the call that reads its tasks.</summary>
    private sealed record CountedPage<TPage, TService, TResult>(string Address, Expression<Func<TService, Task<TResult>>> Read) where TPage : IComponent
    {
        /// <summary>Gives the page the parameters of its route.</summary>
        public Action<ComponentParameterCollectionBuilder<TPage>> Show { get; init; } = _ => { };
    }
}
