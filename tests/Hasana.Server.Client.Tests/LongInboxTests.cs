using System.Globalization;
using Bunit;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>An Inbox of 250 items, a minute apart, item 1 the newest.</summary>
public sealed class LongInboxTests : ShortcutContextBase
{
    private const int COUNT = 250;

    /// <summary>The last place that a list of 100 rows is drawn down to at once.</summary>
    private const int FAR = ListWindow<InboxItemView>.SIZE + ListWindow<InboxItemView>.MOST_ADDED;

    private const string MORE = "#inbox-items-more";

    private readonly StubBrowserSelecting _mouse = new();
    private readonly StubChangeFeed _feed = new();

    public LongInboxTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED.AddHours(5)));
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserClipboard>(new StubBrowserClipboard());
        Services.AddSingleton<IChangeFeed>(_feed);
        DefaultServerAnswers.AnswerInbox(Server, Items(1, COUNT));
    }

    [Theory]
    [InlineData("en", "Show more (150 left)")]
    [InlineData("ar", "عرض المزيد (المتبقي 150)")]
    public void The_first_rows_are_drawn_and_what_is_left_and_new_is_counted_over_all(string code, string more)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        Assert.Equal(IdsOf(1, 100), RowIds(page));
        Assert.Equal(more, page.Find(MORE).TextContent.Trim());
        Assert.Equal(COUNT.ToString(CultureInfo.InvariantCulture), page.Find("#inbox-views .badge").TextContent);
        Assert.Equal(COUNT, _mouse.RowIds.Count);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Showing_more_moves_focus_to_the_first_new_row_until_all_show()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        page.Find(MORE).Click();
        Assert.Equal(IdsOf(1, 200), RowIds(page));
        page.Find(MORE).Click();

        Assert.Equal(IdsOf(1, COUNT), RowIds(page));
        Assert.Empty(page.FindAll(MORE));
        Assert.Equal(["inbox-open-101", "inbox-open-201"], Elements.Focused);
    }

    [Theory]
    [InlineData(InboxView.Archived)]
    [InlineData(InboxView.Snoozed)]
    public void Items_put_away_are_drawn_a_part_at_a_time_too(InboxView view)
    {
        UseLanguage("en");
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default), Items(1, COUNT));
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), Items(1, COUNT));

        Assert.Equal(IdsOf(1, 100), RowIds(ShowInbox(view)));
    }

    [Fact]
    public async Task Another_view_starts_again_at_its_first_rows()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await Keyboard.PressAsync(Shortcut.NextRow);
        page.Find(MORE).Click();

        await OpenAsync(page, InboxLink.PathOf(InboxView.AssignedToMe));

        Assert.Equal(IdsOf(1, 100), RowIds(page));
    }

    [Fact]
    public async Task All_rows_stay_to_be_marked_seen_while_only_one_not_drawn_is_new()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        DefaultServerAnswers.AnswerInbox(Server, Items(1, COUNT).Select(item => item with { IsNew = item.Id == COUNT }).ToList());

        await ArriveAsync(page);

        Assert.Equal(IdsOf(1, 100), RowIds(page));
        Assert.Empty(page.FindAll("#inbox-items .new-dot"));
        Assert.False(page.Find("#mark-seen").HasAttribute("disabled"));
        await page.Find("#mark-seen").ClickAsync();
        Assert.Equal([InboxQueue.AssignedToMe], Server.Sent<IInboxService, InboxQueue>(service => service.MarkQueueSeenAsync(default, default)));
    }

    [Fact]
    public async Task An_item_the_address_names_further_down_is_drawn_and_marked_open_and_closing_it_returns_to_its_row()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        await OpenAsync(page, InboxLink.PathOf(InboxView.All, 230));

        Assert.Equal(IdsOf(1, 230), RowIds(page));
        Assert.Contains("task-row-open", page.Find("#inbox-item-230").ClassList);
        Assert.Equal("true", page.Find("#inbox-open-230").GetAttribute("aria-current"));
        Assert.Equal(InboxLink.PathOf(InboxView.All, 231), page.Find("#next-item").GetAttribute("href"));
        await page.Find("#close-task").ClickAsync();
        page.WaitForAssertion(() => Assert.Equal("inbox-open-230", Elements.Focused[^1]));
        Assert.Contains("inbox-item-230", RowIds(page));
    }

    [Fact]
    public async Task An_item_too_far_down_opens_beside_the_first_rows_and_closing_it_returns_to_the_first()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerInbox(Server, Items(1, FAR + 1));
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        await OpenAsync(page, InboxLink.PathOf(InboxView.All, FAR + 1));

        Assert.Equal(IdsOf(1, 100), RowIds(page));
        await page.Find("#close-task").ClickAsync();
        page.WaitForAssertion(() => Assert.Equal("inbox-open-1", Elements.Focused[^1]));
    }

    [Fact]
    public async Task The_furthest_item_drawn_for_its_link_adds_no_more_than_a_list_adds_at_a_time()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerInbox(Server, Items(1, FAR + COUNT + 100));
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        await OpenAsync(page, InboxLink.PathOf(InboxView.All, FAR));
        Assert.Equal(FAR, RowIds(page).Count);
        Assert.Contains("(350 left)", page.Find(MORE).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stepping_past_the_last_row_drawn_draws_the_next()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);

        await StepAsync(100);
        Assert.Equal(100, RowIds(page).Count);
        await StepAsync(1);

        Assert.Equal("inbox-item-101", Keyboard.Highlighted);
        Assert.Equal(IdsOf(1, 200), RowIds(page));
    }

    [Fact]
    public async Task Extending_the_Selection_past_the_last_row_drawn_draws_the_next_and_archives_them_all()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await StepAsync(100);

        await Keyboard.PressAsync(Shortcut.SelectDown);

        Assert.Equal(["inbox-item-100", "inbox-item-101"], _mouse.SelectedIds);
        Assert.Contains("inbox-item-101", RowIds(page));
        await Keyboard.PressAsync(Shortcut.ArchiveItem);
        Assert.Equal([100L, 101L], Assert.Single(Server.Sent<IInboxService, InboxRowsForm>(service => service.ArchiveRowsAsync(default!, default))).Rows.Select(row => row.ItemId));
    }

    [Fact]
    public async Task Arrivals_keep_the_highlighted_row_drawn()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await StepAsync(98);
        DefaultServerAnswers.AnswerInbox(Server, Items(-4, COUNT + 5));

        await ArriveAsync(page);

        Assert.Equal("inbox-item--4", RowIds(page)[0]);
        Assert.Contains("inbox-item-98", RowIds(page));
    }

    [Fact]
    public async Task Arrivals_keep_the_selected_rows_drawn()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await _mouse.ToggleAsync("inbox-item-100", "inbox-item-5");
        DefaultServerAnswers.AnswerInbox(Server, Items(-4, COUNT + 5));

        await ArriveAsync(page);

        Assert.Equal("inbox-item-5", Keyboard.Highlighted);
        Assert.Equal(["inbox-item-5", "inbox-item-100"], _mouse.SelectedIds);
        Assert.Contains("inbox-item-100", RowIds(page));
    }

    [Fact]
    public async Task An_arrival_joins_the_first_rows_and_draws_no_more_of_them()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        DefaultServerAnswers.AnswerInbox(Server, Items(0, COUNT + 1));

        await ArriveAsync(page);

        Assert.Equal(IdsOf(0, 100), RowIds(page));
        Assert.Equal("Show more (151 left)", page.Find(MORE).TextContent.Trim());
    }

    [Fact]
    public async Task Archiving_the_last_row_drawn_draws_the_next_and_moves_focus_to_it()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        DefaultServerAnswers.AnswerInbox(Server, Items(1, COUNT).Where(item => item.Id != 100).ToList());

        await page.Find("#archive-100").ClickAsync();

        page.WaitForAssertion(() => Assert.Equal("inbox-open-101", Elements.Focused[^1]));
        Assert.Equal([.. IdsOf(1, 99), "inbox-item-101"], RowIds(page));
    }

    [Fact]
    public async Task An_unfolded_group_shows_all_its_items_and_takes_no_place_from_the_rows_below_it()
    {
        UseLanguage("en");
        InboxGroupView group = InboxGroupView.Of([100, 101, 102], new InboxGroupWords("\u2068Mona Al-Saud\u2069 assigned you 3 tasks", null));
        DefaultServerAnswers.AnswerInbox(Server, Items(1, COUNT).Select(item => item.Id is >= 100 and <= 102 ? item with { Group = group } : item).ToList());
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        Assert.Equal("inbox-group-100", RowIds(page)[^1]);

        await page.Find("#inbox-open-group-100").ClickAsync();

        Assert.Equal([.. IdsOf(1, 99), "inbox-group-100", "inbox-item-100", "inbox-item-101", "inbox-item-102"], RowIds(page));
        Assert.Equal("Show more (148 left)", page.Find(MORE).TextContent.Trim());
        await page.Find(MORE).ClickAsync();
        Assert.Equal("inbox-open-103", Elements.Focused[^1]);
        await page.Find("#inbox-open-group-100").ClickAsync();
        Assert.Equal(200, RowIds(page).Count);
    }

    [Fact]
    public void The_link_of_a_message_about_a_group_further_down_draws_it_unfolded_and_focuses_it()
    {
        UseLanguage("en");
        InboxGroupView group = InboxGroupView.Of([240, 241], new InboxGroupWords("\u2068Mona Al-Saud\u2069 assigned you 2 tasks", null));
        DefaultServerAnswers.AnswerInbox(Server, Items(1, COUNT).Select(item => item.Id is 240 or 241 ? item with { Group = group } : item).ToList());
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOfGroup([241]));

        IRenderedComponent<InboxPage> page = RenderSignedIn<InboxPage>(ME);

        page.WaitForAssertion(() => Assert.Contains("inbox-open-group-240", Elements.Focused));
        Assert.Equal(["inbox-group-240", "inbox-item-240", "inbox-item-241"], RowIds(page).TakeLast(3));
    }

    private static List<InboxItemView> Items(int first, int count) => Enumerable.Range(first, count).Select(id => DefaultServerAnswers.INBOX_ITEMS[0] with
    {
        Id = id,
        TaskId = 1000 + id,
        At = DefaultServerAnswers.POSTED.AddHours(4).AddMinutes(-id),
    }).ToList();

    private static IEnumerable<string> IdsOf(int first, int count) => Enumerable.Range(first, count).Select(id => $"inbox-item-{id}");

    private static List<string?> RowIds(IRenderedComponent<InboxPage> page) => page.FindAll("#inbox-items > li[id]").Select(row => row.Id).ToList();

    private Task OpenAsync(IRenderedComponent<InboxPage> page, string path) =>
        page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(path));

    private Task ArriveAsync(IRenderedComponent<InboxPage> page) => page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Inbox, ME.Id)));

    private async Task StepAsync(int count)
    {
        for (int step = 0; step < count; step++)
            await Keyboard.PressAsync(Shortcut.NextRow);
    }
}
