using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.RemoteService;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a project opened again shows once Hasana answers that somebody changed its default meanwhile.</summary>
public sealed class NewerDefaultScreenTests : LocalisedContextBase
{
    private static readonly SavedViewSettings BY_DUE_DATE = new() { Sort = TaskSort.DueDate };
    private static readonly SavedViewSettings BOARD = new() { Layout = ViewLayout.Board };

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public NewerDefaultScreenTests()
    {
        UseLanguage("en");
        Services.AddSingleton<Browser.IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<Browser.IBrowserDragging>(new StubBrowserDragging());
        Services.AddScoped<IRemoteServiceInvoker>(_ => new RecentAnswers(new TextSending(Server), TimeProvider.System));
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], []));
    }

    [Fact]
    public async Task A_page_that_opened_on_the_default_kept_shows_the_newer_one()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty);
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForAssertion(() => Assert.Contains("sort=DueDate", Navigation.Uri));

        newer.SetResult(DefaultOf(BOARD));

        page.WaitForAssertion(() => Assert.EndsWith("?view=board", Navigation.Uri));
        page.WaitForAssertion(() => Assert.Equal((ViewLayout.Board, TaskSort.Position), (ProjectLoads()[^1].Layout, ProjectLoads()[^1].Sort)));
        OpenViewMenu(page);
        Assert.Empty(page.FindAll("#reset-default"));
    }

    [Fact]
    public async Task A_newer_default_that_answers_before_the_page_is_drawn_is_shown()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty);
        newer.SetResult(DefaultOf(BOARD));

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.EndsWith("?view=board", Navigation.Uri));
    }

    [Fact]
    public async Task A_page_the_person_changed_stays_as_it_is()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty);
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement("#sort-menu").Click();
        page.Find("#task-sort-Position").Click();

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, "sort=Position");
    }

    [Fact]
    public async Task A_page_opened_by_a_link_that_names_what_to_show_stays_as_it_is()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync("?sort=DueDate");
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement("#sort-menu");

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, "sort=DueDate");
    }

    /// <summary>Checks that the page still shows what <paramref name="query" /> says once it knows the newer default, which it then differs from and which the person may not save.</summary>
    private void AssertStaysOnceKnown(IRenderedComponent<ProjectPage> page, string query)
    {
        OpenViewMenu(page);
        page.WaitForElement("#reset-default");
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#save-default")));
        Assert.EndsWith($"?{query}", Navigation.Uri);
    }

    /// <summary>Opens the project on its first default, leaves it for the address with <paramref name="query" /> and holds the answer of its default from then on.</summary>
    private async Task<TaskCompletionSource<PageDefault>> OpenAgainAsync(string query)
    {
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), DefaultOf(BY_DUE_DATE));
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        Show().WaitForElement("#sort-menu");
        await DisposeComponentsAsync();
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + query);
        Server.ClearCalls();
        return Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
    }

    private static PageDefault DefaultOf(SavedViewSettings settings) => new(new SavedViewSummary(1, "Default", true, settings), true);

    private IRenderedComponent<ProjectPage> Show() => Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
}
