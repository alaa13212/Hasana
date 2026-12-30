using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>How the address of a project, the Inbox and Search follows the task open beside them.</summary>
public sealed class OpenTaskAddressTests : ProjectPageContextBase
{
    private const long SETUP = DefaultServerAnswers.SETUP_TASK;
    private const long REVIEW = DefaultServerAnswers.REVIEW_TASK;

    private readonly StubBrowserDocument _document = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    /// <summary>Whether the last step took the place of the one before in the browser's history.</summary>
    private bool IsReplaced => Navigation.History.First().Options.ReplaceHistoryEntry;

    public OpenTaskAddressTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserDocument>(_document);
    }

    [Fact]
    public void Opening_a_task_of_a_project_adds_a_step_another_task_replaces_it_and_closing_takes_it_out_keeping_the_rest()
    {
        Navigation.NavigateTo($"{ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH)}&sort=DueDate");
        IRenderedComponent<ProjectPage> page = Show();
        string before = Navigation.Uri;

        page.InvokeAsync(() => page.FindComponent<Board>().Instance.OnOpen.InvokeAsync(SETUP));

        Assert.Equal(($"{before}&task={SETUP}", false), (Navigation.Uri, IsReplaced));
        Assert.Single(page.FindAll("#task-pane"));

        page.InvokeAsync(() => page.FindComponent<Board>().Instance.OnOpen.InvokeAsync(REVIEW));

        Assert.Equal(($"{before}&task={REVIEW}", true), (Navigation.Uri, IsReplaced));

        page.Find("#close-task").Click();

        Assert.Equal((before, true), (Navigation.Uri, IsReplaced));
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Fact]
    public void Going_back_in_the_browser_closes_the_pane_and_the_page_is_not_read_again()
    {
        IRenderedComponent<ProjectPage> page = Show();
        string before = Navigation.Uri;
        int reads = ProjectLoads().Count;
        page.Find($"#task-{SETUP}").Click();

        Navigation.NavigateTo(before);

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.Equal(reads, ProjectLoads().Count);
    }

    [Fact]
    public void Another_tab_keeps_the_task_open()
    {
        Navigation.NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, SETUP));
        IRenderedComponent<ProjectPage> page = Show();

        Assert.All(page.FindAll("#view-tabs a"), tab => Assert.Contains($"task={SETUP}", tab.GetAttribute("href")));
    }

    [Fact]
    public void Going_back_from_text_that_is_not_saved_asks_first()
    {
        IRenderedComponent<ProjectPage> page = Show();
        string before = Navigation.Uri;
        page.Find($"#task-{SETUP}").Click();
        WriteUnsaved(page);

        Navigation.NavigateTo(before);

        Assert.Single(page.FindAll("#task-pane"));
        Assert.Contains($"task={SETUP}", Navigation.Uri);
        page.Find("#request-approval-leave").Click();
        Assert.Empty(page.FindAll("#task-pane"));
        Assert.Equal(before, Navigation.Uri);
    }

    [Fact]
    public async Task A_task_opened_from_an_item_of_the_Inbox_is_named_beside_the_item_and_opens_from_the_address()
    {
        string item = InboxLink.PathOf(InboxView.All, 1);
        Navigation.NavigateTo(item);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        Assert.Equal("true", page.Find("#inbox-item-2 a.row-link").GetAttribute("data-replaces-step"));

        await page.InvokeAsync(() => page.FindComponent<TaskPane>().Instance.OnOpen.InvokeAsync(REVIEW));

        Assert.EndsWith($"{item}&task={REVIEW}", Navigation.Uri);
        Assert.True(IsReplaced);
        Assert.Equal(REVIEW, page.FindComponent<TaskPane>().Instance.TaskId);
        await DisposeComponentsAsync();
        page = Render<InboxPage>();
        Assert.Equal(REVIEW, page.FindComponent<TaskPane>().Instance.TaskId);

        page.Find("#close-task").Click();

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.EndsWith(InboxLink.PathOf(InboxView.All), Navigation.Uri);
        Assert.True(IsReplaced);
        Assert.False(page.Find("#inbox-item-2 a.row-link").HasAttribute("data-replaces-step"));
    }

    [Fact]
    public async Task A_task_opened_in_place_of_one_found_is_named_in_the_address_of_the_search()
    {
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        string search = SearchAddress.Write(new SearchQuery("rig"));
        Navigation.NavigateTo($"{search}&task={SETUP}");
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        await page.InvokeAsync(() => page.FindComponent<TaskPane>().Instance.OnOpen.InvokeAsync(REVIEW));

        Assert.EndsWith($"{search}&task={REVIEW}", Navigation.Uri);
        Assert.True(IsReplaced);
        Assert.Equal(REVIEW, page.FindComponent<TaskPane>().Instance.TaskId);
        page.Find("#close-task").Click();
        Assert.EndsWith(search, Navigation.Uri);
        Assert.True(IsReplaced);
    }

    [Fact]
    public void Going_back_once_the_person_agrees_to_lose_text_goes_back_through_the_history()
    {
        IRenderedComponent<ProjectPage> page = Show();
        string before = Navigation.Uri;
        page.Find($"#task-{SETUP}").Click();
        WriteUnsaved(page);
        int visits = Navigation.History.Count;
        Navigation.NavigateTo(before, new NavigationOptions { HistoryEntryState = "step:3" });
        Assert.Empty(_document.Places);

        page.Find("#request-approval-leave").Click();

        Assert.Equal([3], _document.Places);
        Assert.DoesNotContain(Navigation.History.Take(Navigation.History.Count - visits), visit => visit.State == NavigationState.Succeeded);
        Navigation.NavigateTo(before, new NavigationOptions { HistoryEntryState = "step:3" });
        Assert.Equal(before, Navigation.Uri);
    }

    [Fact]
    public void Another_item_of_the_Inbox_still_takes_the_place_of_the_open_one_once_the_person_agrees_to_lose_text()
    {
        Navigation.NavigateTo(InboxLink.PathOf(InboxView.All, 1));
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        WriteUnsaved(page);
        string other = InboxLink.PathOf(InboxView.All, 2);
        Navigation.NavigateTo(other, new NavigationOptions { ReplaceHistoryEntry = true, HistoryEntryState = "replaced" });

        page.Find("#request-approval-leave").Click();

        Assert.EndsWith(other, Navigation.Uri);
        Assert.True(IsReplaced);
    }

    [Fact]
    public void A_link_that_adds_a_step_still_adds_one_once_the_person_agrees_to_lose_text()
    {
        IRenderedComponent<ProjectPage> page = Show();
        page.Find($"#task-{SETUP}").Click();
        WriteUnsaved(page);
        Navigation.NavigateTo(MyTasksPage.ROUTE);

        page.Find("#request-approval-leave").Click();

        Assert.EndsWith(MyTasksPage.ROUTE, Navigation.Uri);
        Assert.False(IsReplaced);
    }

    /// <summary>Writes a request in the open task's pane and leaves it unsent.</summary>
    private static void WriteUnsaved(IRenderedComponent<IComponent> page)
    {
        page.Find("#request-approval-open").Click();
        page.Find("#review-kind-DecisionRequest").Change(true);
        page.Find("#decision-context").Input("Two quotes came in.");
    }
}
