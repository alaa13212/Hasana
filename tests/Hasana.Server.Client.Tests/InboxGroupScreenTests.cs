using Bunit;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Inbox groups on the Inbox: items 11, 12 and 13, the newest, in one group above item 3.</summary>
public sealed class InboxGroupScreenTests : LocalisedContextBase
{
    private const string WORDS = "\u2068Mona Al-Saud\u2069 assigned you 3 tasks";

    private readonly StubBrowserElements _elements = new();

    public InboxGroupScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED.AddHours(3)));
        UseLanguage("en");
        AnswerInbox(Grouped(11, 12, 13));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_group_is_one_row_that_unfolds_in_place_newest_first_and_folds_again_marking_nothing_seen(string code)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(["inbox-group-11", "inbox-item-3"], RowIds(page));
        Assert.Equal((WORDS, "false"), (page.Find("#inbox-open-group-11").TextContent.Trim(), page.Find("#inbox-open-group-11").GetAttribute("aria-expanded")));
        Assert.Single(page.FindAll("#inbox-group-11 .new-dot"));

        page.Find("#inbox-open-group-11").Click();

        Assert.Equal(["inbox-group-11", "inbox-item-13", "inbox-item-12", "inbox-item-11", "inbox-item-3"], RowIds(page));
        Assert.Equal("true", page.Find("#inbox-open-group-11").GetAttribute("aria-expanded"));
        Assert.Equal(("Task 12", "Launch"), (page.Find("#inbox-open-12").TextContent.Trim(), page.Find("#inbox-item-12 .inbox-project").TextContent));
        Assert.Single(page.FindAll("#inbox-item-12 time"));
        Assert.Empty(page.FindAll("#inbox-item-12 .avatar-initials"));
        AssertFitsAPhone(page);

        page.Find("#inbox-open-group-11").Click();

        Assert.Equal(["inbox-group-11", "inbox-item-3"], RowIds(page));
        AssertNothingSeen();
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_link_of_a_message_shows_the_group_unfolded_and_focused_and_marks_nothing_seen(string code)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOfGroup([12]));

        page.WaitForAssertion(() => Assert.Contains("inbox-open-group-11", _elements.Focused));
        Assert.Equal(["inbox-group-11", "inbox-item-13", "inbox-item-12", "inbox-item-11", "inbox-item-3"], RowIds(page));
        Assert.Empty(page.FindAll("#task-pane"));
        AssertNothingSeen();
        AssertFitsAPhone(page);

        page.Find("#inbox-open-group-11").Click();

        Assert.Equal(["inbox-group-11", "inbox-item-3"], RowIds(page));
    }

    [Fact]
    public void The_link_of_a_message_shows_the_rest_of_the_group_when_its_newest_items_are_gone()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOfGroup([15, 14, 13, 12, 11]));

        page.WaitForAssertion(() => Assert.Contains("inbox-open-group-11", _elements.Focused));
        Assert.Equal(["inbox-group-11", "inbox-item-13", "inbox-item-12", "inbox-item-11", "inbox-item-3"], RowIds(page));
        AssertNothingSeen();
    }

    [Fact]
    public void The_link_of_a_message_whose_items_are_all_gone_shows_the_Inbox_as_it_is()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOfGroup([15, 14]));

        Assert.Equal(["inbox-group-11", "inbox-item-3"], RowIds(page));
        AssertNothingSeen();
    }

    [Fact]
    public async Task The_link_of_a_message_reads_an_open_Inbox_again_for_a_group_that_came_since()
    {
        AnswerInbox();
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        AnswerInbox(Grouped(11, 12, 13));

        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOfGroup([13])));

        page.WaitForAssertion(() => Assert.Contains("inbox-item-11", RowIds(page)));
        AssertNothingSeen();
    }

    [Fact]
    public async Task Enter_on_the_highlighted_group_unfolds_it()
    {
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        ShortcutTarget group = page.FindComponent<Components.RowHighlight>().Instance.Rows[0];

        await page.InvokeAsync(group.OpenAsync);

        Assert.Equal(("inbox-group-11", false), (group.ElementId, group.IsOpenedBeside));
        Assert.Equal(5, RowIds(page).Count);
    }

    [Fact]
    public void A_group_is_New_while_one_of_its_items_is_and_stands_at_the_time_of_its_newest()
    {
        InboxItemView[] items = Grouped(11, 12, 13);
        AnswerInbox([items[0], items[1] with { IsNew = false }, items[2] with { IsNew = false }, DefaultServerAnswers.INBOX_ITEMS[0] with { IsNew = false, At = items[2].At.AddMinutes(1) }]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#inbox-open-group-11").Click();

        Assert.Equal(["inbox-group-11", "inbox-item-13", "inbox-item-12", "inbox-item-11", "inbox-item-1"], RowIds(page).Where(id => id != "inbox-item-3"));
        Assert.Equal(page.Find("#inbox-item-13 time").GetAttribute("datetime"), page.Find("#inbox-group-11 time").GetAttribute("datetime"));
        Assert.Single(page.FindAll("#inbox-group-11 .new-dot"));
        Assert.Empty(page.FindAll("#inbox-item-13 .new-dot"));
        Assert.Single(page.FindAll("#inbox-item-11 .new-dot"));
    }

    [Fact]
    public void Archiving_and_snoozing_the_row_act_on_the_group_and_focus_goes_to_the_next_row_below_it()
    {
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#inbox-open-group-11").Click();
        page.Find("#snooze-group-11").Click();
        page.Find("#snooze-group-11-OneDay").Click();

        SnoozeInboxRowsForm sent = Assert.Single(Server.Sent<IInboxService, SnoozeInboxRowsForm>(service => service.SnoozeRowsAsync(default!, default)));
        Assert.Equal((new InboxRowPick(13, true), SnoozePeriod.OneDay), (Assert.Single(sent.Rows), sent.Period));

        AnswerInbox();
        page.Find("#archive-group-11").Click();

        Assert.Equal([new InboxRowPick(13, true)], Server.PutAway(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal(["inbox-item-3"], RowIds(page));
        page.WaitForAssertion(() => Assert.Equal("inbox-open-3", _elements.Focused[^1]));
    }

    [Fact]
    public void Archiving_one_unfolded_item_sends_it_alone_and_leaves_the_others_unfolded()
    {
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#inbox-open-group-11").Click();

        AnswerInbox(Grouped(12, 13));
        page.Find("#archive-11").Click();

        Assert.Equal([new InboxRowPick(11, false)], Server.PutAway(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal(["inbox-group-12", "inbox-item-13", "inbox-item-12", "inbox-item-3"], RowIds(page));
        page.WaitForAssertion(() => Assert.Equal("inbox-open-3", _elements.Focused[^1]));

        AnswerInbox(Grouped(13) is [{ } last] ? [last with { Group = null }] : []);
        page.Find("#archive-12").Click();

        Assert.Equal(["inbox-item-13", "inbox-item-3"], RowIds(page));
        Assert.Equal("\u2068Mona Al-Saud\u2069 assigned you \u2068Task 13\u2069", page.Find("#inbox-open-13").TextContent.Trim());
    }

    [Theory]
    [InlineData(InboxView.Archived)]
    [InlineData(InboxView.Snoozed)]
    public void A_group_put_away_is_one_row_that_moves_back_whole(InboxView view)
    {
        InboxItemView[] items = Grouped(11, 12, 13);
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default), items);
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), items);

        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(view));
        Assert.Equal(["inbox-group-11"], RowIds(page));
        page.Find("#restore-group-11").Click();

        Assert.Equal([new InboxRowPick(13, true)], Server.PutAway(service => service.RestoreRowsAsync(default!, default)));
    }

    [Fact]
    public void An_address_that_names_an_item_of_a_group_unfolds_it_opens_the_task_and_marks_that_item_seen()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 12));

        Assert.Contains("task-row-open", page.Find("#inbox-item-12").ClassList);
        Assert.Equal([12L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.Equal(InboxLink.PathOf(InboxView.All, 11), page.Find("#next-item").GetAttribute("href"));
    }

    [Fact]
    public void Archiving_the_group_of_the_open_item_opens_the_next_one_outside_it()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 12));

        AnswerInbox();
        page.Find("#archive-group-11").Click();

        Assert.EndsWith(InboxLink.PathOf(InboxView.All, 3), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_arrival_keeps_an_unfolded_group_unfolded()
    {
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        IRenderedComponent<InboxPage> page = RenderSignedIn<InboxPage>(DefaultServerAnswers.ADMIN);
        page.Find("#inbox-open-group-11").Click();

        AnswerInbox(Grouped(11, 12, 13, 14));
        await page.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Inbox, DefaultServerAnswers.ADMIN.Id)));

        Assert.Equal(["inbox-group-11", "inbox-item-14", "inbox-item-13", "inbox-item-12", "inbox-item-11", "inbox-item-3"], RowIds(page));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_item_shows_its_tasks_tags_and_a_group_about_several_tasks_shows_them_on_each_item(string code)
    {
        UseLanguage(code);
        AnswerInbox(Grouped(11, 12).Select(item => item with { Tags = [new TagSummary(item.Id, $"Tag {item.Id}", TagColour.Red)] }).ToArray());
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        Assert.Empty(page.FindAll(".tag-marks"));

        page.Find("#inbox-open-group-11").Click();

        Assert.Equal("Tag 12", page.Find("#inbox-item-12 .tag-marks bdi").TextContent);
        Assert.Equal("Tag 11", page.Find("#inbox-item-11 .tag-marks bdi").TextContent);
        AssertFitsAPhone(page);
    }

    /// <summary>The items with <paramref name="ids" />, a minute apart, in one group.</summary>
    private static InboxItemView[] Grouped(params long[] ids) => ids.Select(id => DefaultServerAnswers.INBOX_ITEMS[0] with
    {
        Id = id,
        TaskId = 20 + id,
        At = DefaultServerAnswers.POSTED.AddHours(1).AddMinutes(id),
        Text = $"\u2068Mona Al-Saud\u2069 assigned you \u2068Task {id}\u2069",
        Subject = $"Task {id}",
        TaskProject = "Launch",
        Group = InboxGroupView.Of(ids, new InboxGroupWords($"\u2068Mona Al-Saud\u2069 assigned you {ids.Length} tasks", null)),
    }).ToArray();

    private static List<string?> RowIds(IRenderedComponent<InboxPage> page) => page.FindAll("#inbox-items > li[id]").Select(row => row.Id).ToList();

    private void AssertNothingSeen()
    {
        Assert.Empty(Server.CallsTo<IInboxService>(service => service.MarkSeenAsync(0, default)));
        Assert.Empty(Server.CallsTo<IInboxService>(service => service.MarkItemsSeenAsync(default!, default)));
    }

    /// <summary>Has the Inbox hold <paramref name="items" /> and item 3.</summary>
    private void AnswerInbox(params InboxItemView[] items) => DefaultServerAnswers.AnswerInbox(Server, [.. items, DefaultServerAnswers.INBOX_ITEMS[2]]);

    private IRenderedComponent<InboxPage> Show(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Render<InboxPage>();
    }
}
