using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.RemoteService;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Components;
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
    private static readonly SavedViewSettings CALENDAR = new() { Layout = ViewLayout.Calendar, CalendarSpan = CalendarSpan.Month };

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public NewerDefaultScreenTests()
    {
        UseLanguage("en");
        Services.AddSingleton<Browser.IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<Browser.IBrowserDragging>(new StubBrowserDragging());
        Services.AddScoped<IRemoteServiceInvoker>(_ => new RecentAnswers(new TextSending(Server), TimeProvider.System));
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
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
        await page.WaitForElement("#display-button").ClickAsync();
        await page.Find("#task-sort-Position").ClickAsync();

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, "sort=Position");
    }

    [Fact]
    public async Task A_page_opened_by_a_link_that_names_what_to_show_stays_as_it_is()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync("?sort=DueDate");
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForElement("#display-button");

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, "sort=DueDate");
    }

    [Fact]
    public async Task A_page_beside_which_the_person_opened_a_task_stays_as_it_is()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty);
        IRenderedComponent<ProjectPage> page = Show();
        await page.WaitForElement($"#task-{DefaultServerAnswers.SETUP_TASK}").ClickAsync();

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, $"sort=DueDate&task={DefaultServerAnswers.SETUP_TASK}");
    }

    [Fact]
    public async Task A_Calendar_the_person_moved_stays_on_its_day()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty, CALENDAR);
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForAssertion(() => Assert.Contains("day=", Navigation.Uri));
        await page.InvokeAsync(() => page.FindComponent<CalendarView>().Instance.OnMove.InvokeAsync(new CalendarPlace(CalendarSpan.Month, new DateOnly(2020, 3, 1))));

        newer.SetResult(DefaultOf(BOARD) with { CanSave = false });

        AssertStaysOnceKnown(page, "view=calendar&day=2020-03-01");
    }

    [Fact]
    public async Task A_Calendar_nobody_moved_shows_the_newer_default()
    {
        TaskCompletionSource<PageDefault> newer = await OpenAgainAsync(string.Empty, CALENDAR);
        IRenderedComponent<ProjectPage> page = Show();
        page.WaitForAssertion(() => Assert.Contains("day=", Navigation.Uri));

        newer.SetResult(DefaultOf(BOARD));

        page.WaitForAssertion(() => Assert.EndsWith("?view=board", Navigation.Uri));
    }

    [Fact]
    public async Task An_item_opened_in_the_Inbox_stays_open()
    {
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), DefaultOf(new SavedViewSettings()));
        Navigation.NavigateTo(InboxLink.ROUTE);
        Render<InboxPage>().WaitForElement("#inbox-item-1");
        await DisposeComponentsAsync();
        Navigation.NavigateTo(InboxLink.ROUTE);
        TaskCompletionSource<PageDefault> newer = Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.WaitForElement("#inbox-item-1");
        page.WaitForAssertion(() => Assert.Contains("view=all", Navigation.Uri));
        string item = InboxLink.PathOf(InboxView.All, 1);
        await page.InvokeAsync(() => Navigation.NavigateTo(item));
        page.WaitForElement("#task-pane");

        newer.SetResult(DefaultOf(new SavedViewSettings { Queue = InboxQueue.Activity }));

        page.WaitForElement("#page-default");
        Assert.EndsWith(item, Navigation.Uri);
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
    private async Task<TaskCompletionSource<PageDefault>> OpenAgainAsync(string query, SavedViewSettings? kept = null)
    {
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), DefaultOf(kept ?? BY_DUE_DATE));
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        Show().WaitForElement("#view-menu-toggle");
        await DisposeComponentsAsync();
        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) + query);
        Server.ClearCalls();
        return Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
    }

    private static PageDefault DefaultOf(SavedViewSettings settings) => new(new SavedViewSummary(1, "Default", true, settings), true);

    private IRenderedComponent<ProjectPage> Show() => Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
}
