using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class InboxPageTests : LocalisedContextBase
{
    private readonly StubInboxService _inbox = new();
    private readonly FakeTimeProvider _clock = new(StubInboxService.POSTED.AddHours(3));

    public InboxPageTests()
    {
        Services.AddSingleton<IInboxService>(_inbox);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "Inbox", "Assigned to me", "Activity", "Mark all as seen", "Archive", "Snooze")]
    [InlineData("ar", "الوارد", "المسندة إليّ", "النشاط", "تحديد الكل كمقروء", "أرشفة", "تأجيل")]
    public void The_Inbox_speaks_its_language(string code, string title, string assigned, string activity, string markSeen, string archive, string snooze)
    {
        UseLanguage(code);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal([assigned, activity], page.FindAll("#inbox-queues [role=tab]").Select(tab => TabName(tab)));
        Assert.Equal(markSeen, page.Find("#mark-seen").TextContent);
        Assert.Equal(archive, page.Find("#archive-1").TextContent);
        Assert.Equal(snooze, page.Find("#snooze-1").TextContent);
    }

    [Fact]
    public void Each_queue_shows_a_badge_counting_only_its_new_items_and_the_first_queue_lists_newest_first()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(["1", "1"], page.FindAll("#inbox-queues [role=tab] .badge").Select(badge => badge.TextContent));
        Assert.Equal("true", page.Find("#queue-AssignedToMe").GetAttribute("aria-selected"));
        Assert.Equal(["inbox-item-1", "inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        Assert.Single(page.FindAll("#inbox-item-1 .badge-primary"));
        Assert.Empty(page.FindAll("#inbox-item-2 .badge-primary"));
    }

    [Fact]
    public void An_item_no_project_page_shows_is_listed_as_words_without_a_link()
    {
        UseLanguage("en");
        _inbox.Items[0] = _inbox.Items[0] with { ProjectId = null };

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Empty(page.FindAll("#inbox-item-1 a"));
        Assert.Contains("assigned you", page.Find("#inbox-item-1").TextContent);
        Assert.Single(page.FindAll("#inbox-item-2 a"));
    }

    [Fact]
    public void An_item_shows_its_words_its_time_and_links_to_its_task_in_its_project()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        IElement link = page.Find("#inbox-item-1 a");
        Assert.Equal("\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", link.TextContent);
        Assert.Equal("/projects/1?task=21", link.GetAttribute("href"));
        Assert.Equal("auto", link.GetAttribute("dir"));
        Assert.Equal("an hour ago", page.Find("#inbox-item-1 time").TextContent);
    }

    [Fact]
    public void Picking_a_queue_lists_its_items()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#queue-Activity").Click();

        Assert.Equal("true", page.Find("#queue-Activity").GetAttribute("aria-selected"));
        Assert.Equal("false", page.Find("#queue-AssignedToMe").GetAttribute("aria-selected"));
        Assert.Equal(["inbox-item-3"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        Assert.Equal([InboxQueue.AssignedToMe, InboxQueue.Activity], _inbox.Read);
    }

    [Fact]
    public void Marking_a_queue_seen_sends_the_queue_and_clears_its_badge_and_new_markers_only()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#mark-seen").Click();

        Assert.Equal([InboxQueue.AssignedToMe], _inbox.Seen);
        Assert.Equal(["1"], page.FindAll("#inbox-queues [role=tab] .badge").Select(badge => badge.TextContent));
        Assert.Empty(page.FindAll("#inbox-items .badge-primary"));
        Assert.Equal(2, page.FindAll("#inbox-items > li").Count);
    }

    [Fact]
    public void Archiving_an_item_sends_it_and_removes_its_row_and_badge()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#archive-1").Click();

        Assert.Equal([1L], _inbox.Archived);
        Assert.Equal(["inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        Assert.Equal(["1"], page.FindAll("#inbox-queues [role=tab] .badge").Select(badge => badge.TextContent));
    }

    [Theory]
    [InlineData("en", SnoozePeriod.ThreeHours, "3 hours")]
    [InlineData("en", SnoozePeriod.OneDay, "1 day")]
    [InlineData("ar", SnoozePeriod.OneWeek, "أسبوع واحد")]
    public void Snoozing_an_item_offers_each_period_sends_the_pick_and_removes_its_row(string code, SnoozePeriod period, string words)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        Assert.Empty(page.FindAll("#snooze-menu-1"));

        page.Find("#snooze-1").Click();
        Assert.Equal(3, page.FindAll("#snooze-menu-1 button").Count);
        Assert.Equal(words, page.Find($"#snooze-1-{period}").TextContent);
        page.Find($"#snooze-1-{period}").Click();

        SnoozeInboxItemForm sent = Assert.Single(_inbox.Snoozed);
        Assert.Equal((1L, period), (sent.ItemId, sent.Period));
        Assert.Equal(["inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
    }

    [Theory]
    [InlineData("en", "Nothing in this queue.")]
    [InlineData("ar", "لا شيء في هذه القائمة.")]
    public void An_empty_queue_says_so(string code, string message)
    {
        UseLanguage(code);
        _inbox.Items.Clear();

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(message, page.Find("p.text-muted").TextContent);
        Assert.Empty(page.FindAll("#inbox-queues .badge"));
    }

    [Fact]
    public void A_refusal_from_the_server_shows_and_leaves_the_row()
    {
        UseLanguage("en");
        _inbox.Refusal = Refusal.UnknownInboxItem;
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#archive-1").Click();

        Assert.Contains("no longer in your Inbox", page.Find("[role=alert]").TextContent);
        Assert.Equal(2, page.FindAll("#inbox-items > li").Count);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_Inbox_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#snooze-1").Click();

        AssertFitsAPhone(page);
    }

    private static string TabName(IElement tab) => tab.QuerySelector("span.tab-name")!.TextContent;
}
