using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Activity;
using Hasana.Application.Intake;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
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
        Services.AddSingleton<IProjectService>(new StubProjectService());
        Services.AddSingleton<ITaskService>(new StubTaskService());
        Services.AddSingleton<ITaskHomeService>(new StubTaskHomeService());
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<IIntakeService>(new StubIntakeService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void A_new_agent_connection_opens_the_connected_agents_page_and_is_seen()
    {
        UseLanguage("en");
        _inbox.Items.Add(new InboxItemView(4, NoticeKind.AgentConnected, new PersonSummary(1, "Huda", "huda@alnoor.example"), null, null,
            "Desk helper was connected to your account", StubInboxService.POSTED, true));
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(InboxPage.PathOf(InboxView.Activity, 4));

        Render<InboxPage>();

        Assert.Equal([4L], _inbox.SeenItems);
        Assert.Equal(ConnectedAgentsPage.ROUTE, navigation.History.First().Uri);
    }

    [Theory]
    [InlineData("en", "Inbox", "Assigned to me", "Team intake", "Reviews for me", "Activity", "Snoozed", "Archive", "Mark all as seen", "Archive", "Snooze")]
    [InlineData("ar", "الوارد", "المسندة إليّ", "طلبات الفريق", "مراجعات بانتظاري", "النشاط", "المؤجلة", "الأرشيف", "تحديد الكل كمقروء", "أرشفة", "تأجيل")]
    public void The_Inbox_speaks_its_language(string code, string title, string assigned, string teamIntake, string reviews, string activity, string snoozed, string archived, string markSeen, string archive, string snooze)
    {
        UseLanguage(code);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal([assigned, teamIntake, reviews, activity, snoozed, archived], page.FindAll("#inbox-views [role=tab]").Select(tab => TabName(tab)));
        Assert.Equal(markSeen, page.Find("#mark-seen").TextContent);
        Assert.Equal(archive, page.Find("#archive-1").TextContent.Trim());
        Assert.Equal(snooze, page.Find("#snooze-1").TextContent.Trim());
    }

    [Fact]
    public void Each_queue_shows_a_badge_counting_only_its_new_items_and_the_first_queue_lists_newest_first()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(["1", "1"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
        Assert.Equal("true", page.Find("#inbox-AssignedToMe").GetAttribute("aria-selected"));
        Assert.Equal(["inbox-item-1", "inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        Assert.Single(page.FindAll("#inbox-item-1 .badge-primary"));
        Assert.Empty(page.FindAll("#inbox-item-2 .badge-primary"));
    }

    [Fact]
    public void Opening_an_item_shows_its_task_beside_the_list_marks_the_item_seen_and_closing_keeps_the_queue()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Activity, 3));

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal([3L], _inbox.SeenItems);
        Assert.Contains("task-row-open", page.Find("#inbox-item-3").ClassList);
        Assert.Equal(["1"], page.FindAll("#inbox-views .badge").Select(badge => badge.TextContent));
        page.Find("#close-task").Click();
        Assert.Empty(page.FindAll("#task-pane"));
        Assert.EndsWith("/inbox?view=activity", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal("true", page.Find("#inbox-Activity").GetAttribute("aria-selected"));
    }

    [Fact]
    public void Opening_an_item_already_seen_marks_nothing()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.AssignedToMe, 2));

        Assert.Equal("Review shots", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Empty(_inbox.SeenItems);
    }

    [Theory]
    [InlineData("en", "snoozed", "Nothing is snoozed.")]
    [InlineData("ar", "snoozed", "لا شيء مؤجل.")]
    [InlineData("en", "archived", "Nothing is archived.")]
    [InlineData("ar", "archived", "لا شيء في الأرشيف.")]
    public void The_snoozed_and_archive_views_say_when_they_are_empty_and_offer_no_mark_as_seen(string code, string view, string message)
    {
        UseLanguage(code);

        IRenderedComponent<InboxPage> page = Show($"/inbox?view={view}");

        Assert.Equal(message, page.Find("p.text-muted").TextContent);
        Assert.Empty(page.FindAll("#mark-seen"));
    }

    [Fact]
    public void A_snoozed_item_says_when_it_returns_and_can_come_back_now()
    {
        UseLanguage("en");
        _inbox.Away.Add(_inbox.Items[0] with { Id = 9, SnoozedUntil = StubInboxService.POSTED.AddHours(6) });

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Snoozed));

        Assert.Contains("Returns 3 hours from now", page.Find("#inbox-item-9 .snoozed-until").TextContent);
        Assert.Empty(page.FindAll("#snooze-9"));
        Assert.Single(page.FindAll("#archive-9"));
        page.Find("#restore-9").Click();
        Assert.Equal([9L], _inbox.Restored);
        Assert.Empty(page.FindAll("#inbox-items"));
    }

    [Fact]
    public void An_archived_item_is_only_offered_its_way_back()
    {
        UseLanguage("en");
        _inbox.PutAway.Add(_inbox.Items[0] with { Id = 9 });

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Archived));

        Assert.Empty(page.FindAll("#snooze-9, #archive-9"));
        page.Find("#restore-9").Click();
        Assert.Equal([9L], _inbox.Restored);
    }

    [Fact]
    public void An_item_shows_its_words_its_time_and_opens_its_task_at_the_Inboxs_own_address()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        IElement link = page.Find("#inbox-item-1 a");
        Assert.Equal("\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", link.TextContent);
        Assert.Equal("/inbox?view=assignedtome&item=1", link.GetAttribute("href"));
        Assert.Equal("auto", link.GetAttribute("dir"));
        Assert.Equal("an hour ago", page.Find("#inbox-item-1 time").TextContent);
    }

    [Fact]
    public void Picking_a_queue_lists_its_items()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Services.GetRequiredService<NavigationManager>().NavigateTo(page.Find("#inbox-Activity").GetAttribute("href")!);

        Assert.Equal("true", page.Find("#inbox-Activity").GetAttribute("aria-selected"));
        Assert.Equal("false", page.Find("#inbox-AssignedToMe").GetAttribute("aria-selected"));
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
        Assert.Equal(["1"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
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
        Assert.Equal(["1"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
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
        Assert.Empty(page.FindAll("#inbox-views .badge"));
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

    [Fact]
    public void Opening_a_departure_goes_to_the_Intake_of_the_team_that_was_left()
    {
        UseLanguage("en");
        _inbox.Items.Add(new InboxItemView(5, NoticeKind.LeftTeam, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, null, "Omar Salem left Art", StubInboxService.POSTED, true, TeamId: 1));
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxPage.PathOf(InboxView.TeamIntake, 5));

        Assert.Equal([5L], _inbox.SeenItems);
        Assert.EndsWith(IntakePage.PathOf(1), navigation.Uri);
    }

    private IRenderedComponent<InboxPage> Show(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Render<InboxPage>();
    }

    private static string TabName(IElement tab) => tab.QuerySelector("span.tab-name")!.TextContent;
}
