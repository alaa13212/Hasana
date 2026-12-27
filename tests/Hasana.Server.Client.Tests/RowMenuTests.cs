using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Likes;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Application.Projects;
using Hasana.Server.Client.Selecting;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The menu that a right click on the row of a task opens.</summary>
public sealed class RowMenuTests : ShortcutContextBase
{
    private const string ROW = "task-21";
    private const string OTHER_ROW = "task-99";

    private readonly StubBrowserSelecting _mouse = new();

    public RowMenuTests()
    {
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Answer(MINE_TO_CHANGE with { CanDelete = true });
    }

    [Theory]
    [InlineData("en", "Mark complete", "Open in a new tab", "Delete task")]
    [InlineData("ar", "تحديد كمكتملة", "فتح في علامة تبويب جديدة", "حذف المهمة")]
    public async Task A_right_click_highlights_the_row_and_lists_what_the_person_may_do(string code, string first, string beforeLast, string last)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowPage();

        await AskAsync(page);

        Assert.Equal(ROW, Keyboard.Highlighted);
        Assert.Equal("--pointer-left: 120.5px; --pointer-top: 80px", page.Find(".row-menu").GetAttribute("style"));
        Assert.Contains(RowMenu.ID, Elements.Focused);
        IReadOnlyList<string> names = page.FindAll($"#{RowMenu.ID} > .btn").Select(NameOf).ToList();
        Assert.Equal((first, beforeLast, last), (names[0], names[^2], names[^1]));
        IElement tab = page.Find("#row-menu-act-OpenInNewTab");
        Assert.Equal(("_blank", ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, TASK)), (tab.GetAttribute("target"), tab.GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task What_the_task_allows_is_awaited_in_the_open_menu()
    {
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        IRenderedComponent<ProjectPage> page = ShowPage();

        _ = AskAsync(page);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        reading.SetResult(READ_ONLY);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        Assert.Empty(page.FindAll("#row-menu-act-DeleteTask"));
        Assert.NotEmpty(page.FindAll("#row-menu-act-CopyTaskLink"));
    }

    [Fact]
    public async Task A_status_picked_shows_before_the_server_answers_and_returns_when_it_is_refused()
    {
        TaskCompletionSource<object?> saving = Server.Hold<ITaskService>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        Assert.Empty(page.FindAll($"#{ROW} .task-done"));
        await AskAsync(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-MarkComplete").Click());

        page.WaitForAssertion(() => Assert.Equal(nameof(WorkStatus.Done), StatusOf(page)));
        Assert.Empty(page.FindAll(".row-menu"));

        saving.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));

        page.WaitForAssertion(() => Assert.Equal(nameof(WorkStatus.ToDo), StatusOf(page)));
        Assert.NotEmpty(Said);
    }

    [Fact]
    public async Task A_like_picked_shows_before_the_server_answers()
    {
        Server.Hold<ILikeService>(service => service.SetLikeAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-Like").Click());

        page.WaitForAssertion(() => Assert.Contains("1", page.Find($"#{ROW} .like").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Escape_and_a_click_beside_the_menu_close_it_and_return_to_the_row(bool isByKey)
    {
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        if (isByKey)
            await page.Find($"#{RowMenu.ID}").KeyDownAsync("Escape");
        else
            await page.Find("[data-menu-backdrop]").ClickAsync();

        Assert.Empty(page.FindAll(".row-menu"));
        Assert.Equal(ROW, Keyboard.Highlighted);
    }

    [Fact]
    public async Task A_row_that_has_left_the_page_opens_no_menu()
    {
        IRenderedComponent<ProjectPage> page = ShowPage();

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace(OTHER_ROW, 0, 0)));

        Assert.Empty(page.FindAll(".row-menu"));
    }

    private static string NameOf(IElement line) => line.QuerySelector("span:not(.palette-keys)")?.TextContent ?? line.TextContent.Trim();

    private static string? StatusOf(IRenderedComponent<ProjectPage> page) => page.Find($"#check-{TASK}").GetAttribute("data-status");

    private IRenderedComponent<ProjectPage> ShowPage()
    {
        ShowKeys();
        return ShowProject();
    }

    private Task AskAsync(IRenderedComponent<ProjectPage> page) => page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace(ROW, 120.5, 80)));
}
