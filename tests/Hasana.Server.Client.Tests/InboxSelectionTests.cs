using Bunit;
using Hasana.Application.Inbox;
using Hasana.Application.Selections;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Palette;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>A Selection in the queues of the Inbox: items 11 and 12 in one group, above items 1, 2 and 3.</summary>
public sealed class InboxSelectionTests : ShortcutContextBase
{
    private const string GROUP = "inbox-group-11";

    private readonly StubBrowserSelecting _mouse = new();

    public InboxSelectionTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED.AddHours(5)));
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserClipboard>(new StubBrowserClipboard());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<IInboxService>(service => service.ArchiveRowsAsync(default!, default));
        Server.Answer<IInboxService>(service => service.SnoozeRowsAsync(default!, default));
        Server.Answer<IInboxService>(service => service.RestoreRowsAsync(default!, default));
        DefaultServerAnswers.AnswerInbox(Server, [Grouped(11), Grouped(12), .. DefaultServerAnswers.INBOX_ITEMS]);
    }

    [Theory]
    [InlineData("en", "2 items selected")]
    [InlineData("ar", "عنصران محددان")]
    public async Task Items_and_a_folded_group_are_archived_together_and_no_task_changes(string code, string count)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await _mouse.ToggleAsync(GROUP, "inbox-item-1");
        Assert.Equal(count, page.Find("#selection-count").TextContent);
        AssertFitsAPhone(page);
        DefaultServerAnswers.AnswerInbox(Server, [.. DefaultServerAnswers.INBOX_ITEMS.Skip(1)]);

        await page.Find("#selection-archive").ClickAsync();

        InboxRowsForm sent = Assert.Single(Server.Sent<IInboxService, InboxRowsForm>(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal([new InboxRowPick(12, true), new InboxRowPick(1, false)], sent.Rows);
        Assert.Empty(_mouse.SelectedIds);
        Assert.Empty(page.FindAll("#selection-bar"));
        page.WaitForAssertion(() => Assert.Equal("inbox-open-3", Elements.Focused[^1]));
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.GetStandingAsync(default!, default)));
    }

    [Fact]
    public async Task Shift_with_J_goes_on_from_the_highlighted_item_and_E_archives_all()
    {
        ShowInbox(InboxView.All);
        await Keyboard.PressAsync(Shortcut.NextRow);
        await Keyboard.PressAsync(Shortcut.SelectDown);
        await Keyboard.PressAsync(Shortcut.SelectDown);
        Assert.Equal([GROUP, "inbox-item-1", "inbox-item-3"], _mouse.SelectedIds);

        await Keyboard.PressAsync(Shortcut.ArchiveItem);

        Assert.Equal(3, Assert.Single(Server.Sent<IInboxService, InboxRowsForm>(service => service.ArchiveRowsAsync(default!, default))).Rows.Count);
    }

    [Fact]
    public async Task Z_offers_the_periods_and_snoozes_all_for_the_one_picked()
    {
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await _mouse.ToggleAsync("inbox-item-1", "inbox-item-3");

        await Keyboard.PressAsync(Shortcut.SnoozeItem);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#selection-snooze-OneDay")));
        await page.Find("#selection-snooze-OneDay").ClickAsync();

        SnoozeInboxRowsForm sent = Assert.Single(Server.Sent<IInboxService, SnoozeInboxRowsForm>(service => service.SnoozeRowsAsync(default!, default)));
        Assert.Equal(SnoozePeriod.OneDay, sent.Period);
        Assert.Equal([1L, 3L], sent.Rows.Select(row => row.ItemId));
    }

    [Theory]
    [InlineData(InboxView.Archived, false)]
    [InlineData(InboxView.Snoozed, true)]
    public async Task Items_put_away_are_moved_back_together(InboxView view, bool canArchive)
    {
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default), DefaultServerAnswers.INBOX_ITEMS);
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), DefaultServerAnswers.INBOX_ITEMS);
        IRenderedComponent<InboxPage> page = ShowInbox(view);
        await _mouse.ToggleAsync("inbox-item-1", "inbox-item-2");
        Assert.Equal(canArchive, page.FindAll("#selection-archive").Count == 1);
        Assert.Empty(page.FindAll("#selection-snooze-button"));

        await Keyboard.PressAsync(Shortcut.RestoreItem);

        Assert.Equal([1L, 2L], Assert.Single(Server.Sent<IInboxService, InboxRowsForm>(service => service.RestoreRowsAsync(default!, default))).Rows.Select(row => row.ItemId));
    }

    [Theory]
    [InlineData("en", "Selected Inbox items can only be archived, snoozed or moved back.")]
    [InlineData("ar", "لا يمكن في عناصر الوارد المحددة إلا أرشفتها أو تأجيلها أو إعادتها.")]
    public async Task Keys_that_change_tasks_only_say_what_can_be_done(string code, string words)
    {
        UseLanguage(code);
        ShowInbox(InboxView.All);
        await _mouse.ToggleAsync("inbox-item-1", "inbox-item-2");

        foreach (Shortcut shortcut in new[] { Shortcut.CompleteTask, Shortcut.AssignToMe, Shortcut.FollowTask, Shortcut.LikeTask, Shortcut.CopySelection })
        {
            await Keyboard.PressAsync(shortcut);
            Assert.Equal(words, Said);
        }

        Assert.Empty(Statuses());
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.SetStatusAsync(default!, default)));
    }

    [Fact]
    public async Task An_unfolded_group_is_picked_item_by_item()
    {
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await page.Find("#inbox-open-group-11").ClickAsync();
        Assert.DoesNotContain(GROUP, _mouse.RowIds);

        await _mouse.ToggleAsync("inbox-item-11", "inbox-item-12");
        await Keyboard.PressAsync(Shortcut.ArchiveItem);

        Assert.Equal([new InboxRowPick(12, false), new InboxRowPick(11, false)], Assert.Single(Server.Sent<IInboxService, InboxRowsForm>(service => service.ArchiveRowsAsync(default!, default))).Rows);
    }

    [Fact]
    public async Task The_Selection_stays_while_an_item_is_opened_beside_it()
    {
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await _mouse.ToggleAsync("inbox-item-1", "inbox-item-2");

        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.All, 3)));

        Assert.Equal(["inbox-item-1", "inbox-item-2"], _mouse.SelectedIds);
    }

    [Theory]
    [InlineData("en", "2 items selected", "Archive", "Snooze")]
    [InlineData("ar", "عنصران محددان", "أرشفة", "تأجيل")]
    public async Task The_palette_starts_with_what_puts_the_items_away(string code, string heading, string archive, string snooze)
    {
        UseLanguage(code);
        ShowInbox(InboxView.All);
        IRenderedComponent<CommandPalette> palette = Render<CommandPalette>(parameters => parameters.Add(shown => shown.Me, ME));
        await _mouse.ToggleAsync("inbox-item-1", "inbox-item-2");

        await palette.InvokeAsync(palette.Instance.OpenAsync);

        Assert.Equal(heading, palette.Find("#command-palette [role=group] > .palette-heading").TextContent.Trim());
        Assert.Equal([archive, snooze], palette.FindAll("[id^=palette-act-] .palette-name").Select(name => name.TextContent.Trim()));
    }

    /// <summary>One of the two items of the group.</summary>
    private static InboxItemView Grouped(long id) => DefaultServerAnswers.INBOX_ITEMS[0] with
    {
        Id = id,
        TaskId = 20 + id,
        At = DefaultServerAnswers.POSTED.AddHours(3).AddMinutes(id),
        Subject = $"Task {id}",
        Group = InboxGroupView.Of([11, 12], new InboxGroupWords("\u2068Mona Al-Saud\u2069 assigned you 2 tasks", null)),
    };
}
