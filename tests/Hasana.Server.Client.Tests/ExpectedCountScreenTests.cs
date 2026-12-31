using Bunit;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The count of what is expected after a task's name, in a list and among what a search found, and on its card.</summary>
public sealed class ExpectedCountScreenTests : LocalisedContextBase
{
    private static readonly TaskRow TASK = new(21, "Set up the rig", WorkStatus.ToDo, 0);

    [Theory]
    [InlineData("en", "1 of 3 delivered", "3 of 3 delivered")]
    [InlineData("ar", "سُلِّم 1 من 3", "سُلِّم 3 من 3")]
    public void A_task_with_a_list_says_how_much_is_delivered_and_turns_green_once_all_is(string code, string some, string all)
    {
        UseLanguage(code);

        IRenderedComponent<TaskFlags> partly = Show(new ExpectedProgress(1, 3));
        IRenderedComponent<TaskFlags> wholly = Show(new ExpectedProgress(3, 3));

        Assert.Equal((some, some, "1/3"), WordsOf(partly));
        Assert.Equal((all, all, "3/3"), WordsOf(wholly));
        Assert.Equal("ltr", partly.Find(".expected-count bdi").GetAttribute("dir"));
        Assert.Equal((false, true), (partly.Find(".expected-count").ClassList.Contains("is-complete"), wholly.Find(".expected-count").ClassList.Contains("is-complete")));
        Assert.NotEqual(partly.Find("svg").InnerHtml, wholly.Find("svg").InnerHtml);
    }

    [Fact]
    public void A_task_of_which_nothing_is_needed_shows_no_count() => Assert.Empty(Show(new ExpectedProgress(0, 0)).FindAll(".expected-count"));

    [Fact]
    public void A_card_with_nothing_else_to_say_shows_the_count()
    {
        IRenderedComponent<TaskCard> card = Render<TaskCard>(parameters => parameters.Add(shown => shown.Task, TASK with { Expected = new ExpectedProgress(0, 2) }));

        Assert.Equal("0/2", card.Find(".card-facts .expected-count bdi").TextContent);
    }

    [Fact]
    public void A_row_follows_what_its_open_task_shows_as_delivered()
    {
        ExpectedDeliverableView missing = new(11, "Hero", string.Empty, null, null);
        TaskDetail before = DefaultServerAnswers.BARE_TASK_DETAIL with { Expected = new ExpectedDeliverablesView([missing], CanAdd: false) };
        TaskDetail after = before.Expecting(before.Expected.With(missing.Delivered(HandedOverView.NOTHING)));

        Assert.Equal(new ExpectedProgress(1, 1), (TASK with { Expected = before.Expected.Progress }).Following(before, after).Expected);
    }

    [Theory]
    [InlineData("en", "1 of 3 delivered")]
    [InlineData("ar", "سُلِّم 1 من 3")]
    public void A_found_task_with_a_list_shows_its_count_after_its_name_and_one_without_shows_none(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<SearchPage> page = ShowFound(TASK with { Expected = new ExpectedProgress(1, 3) }, TASK with { Id = 22 });

        Assert.Equal(words, page.Find("#search-task-21 .item-name > a + .expected-count .sr-only").TextContent);
        Assert.Equal("1/3", page.Find("#search-task-21 .expected-count bdi").TextContent);
        Assert.Empty(page.FindAll("#search-task-22 .expected-count"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task The_count_of_a_found_task_follows_an_item_handed_over_in_the_pane_beside_it_before_the_server_answers()
    {
        ExpectedDeliverableView missing = new(11, "Hero", string.Empty, null, null) { Rights = new ExpectedRights(CanChange: false, CanHandOver: true, CanTakeBack: false, CanMarkNotNeeded: false, CanPutBack: false) };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.BARE_TASK_DETAIL with { Id = TASK.Id, Expected = new ExpectedDeliverablesView([missing], CanAdd: false) });
        TaskCompletionSource<object?> pending = Server.Hold<IExpectedDeliverableService>(service => service.HandOverAsync(default!, default));
        IRenderedComponent<SearchPage> page = ShowFound(TASK with { Expected = new ExpectedProgress(0, 1) });
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{SearchAddress.Write(new SearchQuery("rig"))}&task=21");

        Task pressed = page.WaitForElement("#hand-over-expected-11").ClickAsync();

        await page.WaitForAssertionAsync(() => Assert.Equal("1/1", page.Find("#search-task-21 .expected-count bdi").TextContent));
        pending.SetResult(null);
        await pressed;
    }

    private IRenderedComponent<SearchPage> ShowFound(params TaskRow[] rows)
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        TaskResult[] found = rows.Select(row => new TaskResult(row.Id, row.Name, row.Status, 1, "Spring release") { Row = row }).ToArray();
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty with { Tasks = new SearchGroup<TaskResult>(found, found.Length) });
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(new SearchQuery("rig")));
        return Render<SearchPage>();
    }

    private static (string? Hovered, string Read, string Seen) WordsOf(IRenderedComponent<TaskFlags> flags) =>
        (flags.Find(".expected-count").GetAttribute("title"), flags.Find(".expected-count .sr-only").TextContent, flags.Find(".expected-count [aria-hidden=true] bdi").TextContent);

    private IRenderedComponent<TaskFlags> Show(ExpectedProgress progress) => Render<TaskFlags>(parameters => parameters.Add(flags => flags.Task, TASK with { Expected = progress }));
}
