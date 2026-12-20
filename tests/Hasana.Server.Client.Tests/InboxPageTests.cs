using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class InboxPageTests : LocalisedContextBase
{
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED.AddHours(3));

    public InboxPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void A_new_agent_connection_opens_the_connected_agents_page_and_is_seen()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [.. DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue),
                   new InboxItemView(4, NoticeKind.AgentConnected, new PersonSummary(1, "Huda", "huda@alnoor.example"), null, null,
                       "Desk helper was connected to your account", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(InboxPage.PathOf(InboxView.Activity, 4));

        Render<InboxPage>();

        Assert.Equal([4L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.Equal(ConnectedAgentsPage.ROUTE, navigation.History.First().Uri);
    }

    [Fact]
    public void A_Due_date_moved_by_waiting_shows_no_persons_avatar()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), _ =>
        [
            new InboxItemView(5, NoticeKind.DueDateExtendedPastRequested, new PersonSummary(1, "Huda", "huda@alnoor.example"), null, null,
                "Waiting moved the Due date", DefaultServerAnswers.POSTED, true),
        ]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Empty(page.FindAll("#inbox-item-5 [data-initials]"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void An_infected_file_shows_a_file_icon_in_place_of_a_persons_avatar(string code)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), _ =>
        [
            new InboxItemView(6, NoticeKind.FileInfected, new PersonSummary(1, "Huda", "huda@alnoor.example"), null, null,
                "Malware was found in virus.exe", DefaultServerAnswers.POSTED, true),
        ]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Empty(page.FindAll("#inbox-item-6 [data-initials]"));
        IRenderedComponent<Icon> file = Render<Icon>(parameters => parameters.Add(icon => icon.Name, IconName.File));
        Assert.Equal(file.Find("svg").InnerHtml, page.Find("#inbox-item-6 .avatar-initials svg").InnerHtml);
    }

    [Theory]
    [InlineData("en", "Inbox", "Assigned to me", "Team intake", "Reviews for me", "Waiting on others", "Activity", "Archive", "Mark all as seen", "Archive", "Snooze")]
    [InlineData("ar", "الوارد", "المسندة إليّ", "طلبات الفريق", "مراجعات بانتظاري", "بانتظار الآخرين", "النشاط", "الأرشيف", "تحديد الكل كمقروء", "أرشفة", "تأجيل")]
    public void The_Inbox_speaks_its_language(string code, string title, string assigned, string teamIntake, string reviews, string waiting, string activity, string archived, string markSeen, string archive, string snooze)
    {
        UseLanguage(code);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal([title, archived], page.FindAll("#inbox-views [role=tab]").Select(tab => TabName(tab)));
        page.Find("#inbox-queue").Click();
        Assert.Equal([assigned, reviews, teamIntake, waiting, activity], page.FindAll("#inbox-queues .picker-option > span.flex-1").Skip(1).Select(name => name.TextContent));
        Assert.Equal(markSeen, page.Find("#mark-seen").TextContent);
        Assert.Equal(archive, page.Find("#archive-1").TextContent.Trim());
        Assert.Equal(snooze, page.Find("#snooze-1").TextContent.Trim());
    }

    [Fact]
    public void One_feed_holds_every_queue_new_items_first_and_each_queue_counts_only_its_new_items()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(["2"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
        Assert.Equal("true", page.Find("#inbox-All").GetAttribute("aria-selected"));
        Assert.Equal(["inbox-item-1", "inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        page.Find("#inbox-queue").Click();
        Assert.Equal(["1"], page.FindAll("#inbox-AssignedToMe .badge").Select(badge => badge.TextContent));
        Assert.Equal(["1"], page.FindAll("#inbox-Activity .badge").Select(badge => badge.TextContent));
        Assert.Single(page.FindAll("#inbox-item-1 .badge-primary"));
        Assert.Empty(page.FindAll("#inbox-item-2 .badge-primary"));
    }

    [Fact]
    public void Opening_an_item_shows_its_task_beside_the_list_marks_the_item_seen_and_closing_keeps_the_queue()
    {
        UseLanguage("en");

        Server.Answer<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default), () =>
        {
            bool isSeen = Server.CallsTo<IInboxService>(service => service.MarkSeenAsync(0, default)).Count > 0;
            InboxItemView[] items = [DefaultServerAnswers.INBOX_ITEMS[0], DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2] with { IsNew = !isSeen }];
            return Enum.GetValues<InboxQueue>().Select(queue => new InboxQueueSummary(queue, items.Count(item => InboxItem.QueueOf(item.Kind, default) == queue && item.IsNew))).ToArray();
        });
        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Activity, 3));

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal([3L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.Contains("task-row-open", page.Find("#inbox-item-3").ClassList);
        Assert.Equal(["1"], page.FindAll("#inbox-views .badge").Select(badge => badge.TextContent));
        page.Find("#close-task").Click();
        Assert.Empty(page.FindAll("#task-pane"));
        Assert.EndsWith("/inbox?view=activity", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Contains("filter-on", page.Find("#inbox-queue").ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void Opening_an_item_already_seen_marks_nothing()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.AssignedToMe, 2));

        Assert.Equal("Review shots", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Empty(Server.CallsTo<IInboxService>(service => service.MarkSeenAsync(0, default)));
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
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default),
            [DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 9, SnoozedUntil = DefaultServerAnswers.POSTED.AddHours(6) }]);

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Snoozed));

        Assert.Contains("Returns 3 hours from now", page.Find("#inbox-item-9 .snoozed-until").TextContent);
        Assert.Empty(page.FindAll("#snooze-9"));
        Assert.Single(page.FindAll("#archive-9"));
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), Array.Empty<InboxItemView>());
        page.Find("#restore-9").Click();
        Assert.Equal([9L], Server.Sent<IInboxService, long>(service => service.RestoreAsync(0, default)));
        Assert.Empty(page.FindAll("#inbox-items"));
    }

    [Fact]
    public void An_archived_item_is_only_offered_its_way_back()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default),
            [DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 9 }]);

        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.Archived));

        Assert.Empty(page.FindAll("#snooze-9, #archive-9"));
        page.Find("#restore-9").Click();
        Assert.Equal([9L], Server.Sent<IInboxService, long>(service => service.RestoreAsync(0, default)));
    }

    [Fact]
    public void An_item_shows_its_words_its_time_and_opens_its_task_at_the_Inboxs_own_address()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        IElement link = page.Find("#inbox-item-1 a");
        Assert.Equal("\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", link.TextContent);
        Assert.Equal("/inbox?view=all&item=1", link.GetAttribute("href"));
        Assert.Equal("auto", link.GetAttribute("dir"));
        Assert.Equal("an hour ago", page.Find("#inbox-item-1 time").TextContent);
    }

    [Fact]
    public void Picking_a_queue_lists_its_items()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#inbox-queue").Click();

        Services.GetRequiredService<NavigationManager>().NavigateTo(page.Find("#inbox-Activity").GetAttribute("href")!);

        Assert.Equal(["inbox-item-3"], page.FindAll("#inbox-items > li").Select(item => item.Id));
        Assert.Equal("Activity", page.Find("#inbox-queue").TextContent.Trim());
        Assert.Equal(InboxQueue.Activity, Server.Sent<IInboxService, InboxQueue>(service => service.GetItemsAsync(default, default))[^1]);
    }

    [Fact]
    public void Marking_everything_seen_sends_each_queue_holding_new_items()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { IsNew = false }, DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2] with { IsNew = false });
        page.Find("#mark-seen").Click();

        Assert.Equal([InboxQueue.AssignedToMe, InboxQueue.Activity], Server.Sent<IInboxService, InboxQueue>(service => service.MarkQueueSeenAsync(default, default)));
        Assert.Empty(page.FindAll("#inbox-views [role=tab] .badge"));
        Assert.Empty(page.FindAll("#inbox-items .badge-primary"));
        Assert.Equal(3, page.FindAll("#inbox-items > li").Count);
    }

    [Fact]
    public void Marking_a_queue_seen_sends_only_that_queue()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Show(InboxPage.PathOf(InboxView.AssignedToMe));

        page.Find("#mark-seen").Click();

        Assert.Equal([InboxQueue.AssignedToMe], Server.Sent<IInboxService, InboxQueue>(service => service.MarkQueueSeenAsync(default, default)));
    }

    [Fact]
    public void Archiving_an_item_sends_it_and_removes_its_row_and_badge()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2]);
        page.Find("#archive-1").Click();

        Assert.Equal([1L], Server.Sent<IInboxService, long>(service => service.ArchiveAsync(0, default)));
        Assert.Equal(["inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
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
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2]);
        page.Find($"#snooze-1-{period}").Click();

        SnoozeInboxItemForm sent = Assert.Single(Server.Sent<IInboxService, SnoozeInboxItemForm>(service => service.SnoozeAsync(default!, default)));
        Assert.Equal((1L, period), (sent.ItemId, sent.Period));
        Assert.Equal(["inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li").Select(item => item.Id));
    }

    [Theory]
    [InlineData("en", "Nothing in this queue.")]
    [InlineData("ar", "لا شيء في هذه القائمة.")]
    public void An_empty_queue_says_so(string code, string message)
    {
        UseLanguage(code);
        AnswerInbox();

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(message, page.Find("p.text-muted").TextContent);
        Assert.Empty(page.FindAll("#inbox-views .badge"));
    }

    [Fact]
    public void A_refusal_from_the_server_shows_and_leaves_the_row()
    {
        UseLanguage("en");
        Server.Refuse<IInboxService>(service => service.ArchiveAsync(0, default), Refusal.UnknownInboxItem);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#archive-1").Click();

        Assert.Contains("no longer in your Inbox", page.Find("[role=alert]").TextContent);
        Assert.Equal(3, page.FindAll("#inbox-items > li").Count);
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
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.TeamIntake
                ? [new InboxItemView(5, NoticeKind.LeftTeam, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, null, "Omar Salem left Art", DefaultServerAnswers.POSTED, true, TeamId: 1)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxPage.PathOf(InboxView.TeamIntake, 5));

        Assert.Equal([5L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(IntakePage.PathOf(1), navigation.Uri);
    }

    [Fact]
    public void Opening_a_mention_in_a_Project_description_goes_to_the_Overview_of_the_project()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [new InboxItemView(6, NoticeKind.MentionedInProject, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, DefaultServerAnswers.LAUNCH, "Omar Salem mentioned you in the description of the project Launch", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxPage.PathOf(InboxView.Activity, 6));

        Assert.Equal([6L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), navigation.Uri);
    }

    [Theory]
    [InlineData("en", NoticeKind.StatusUpdateDue, InboxQueue.AssignedToMe, InboxView.AssignedToMe, "A status update for Launch is due today")]
    [InlineData("ar", NoticeKind.StatusUpdateDue, InboxQueue.AssignedToMe, InboxView.AssignedToMe, "تحديث حالة المشروع Launch مستحق اليوم")]
    [InlineData("en", NoticeKind.StatusLate, InboxQueue.Activity, InboxView.Activity, "The project Launch is status late")]
    [InlineData("ar", NoticeKind.StatusLate, InboxQueue.Activity, InboxView.Activity, "تأخر تحديث حالة المشروع Launch")]
    public void Opening_a_Status_update_notice_goes_to_the_Overview_of_the_project(string code, NoticeKind kind, InboxQueue queue, InboxView view, string text)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            asked => asked == queue
                ? [new InboxItemView(7, kind, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, DefaultServerAnswers.LAUNCH, text, DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == asked).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Assert.Equal(text, Show(InboxPage.PathOf(view)).Find("#inbox-open-7").TextContent.Trim());
        Show(InboxPage.PathOf(view, 7));

        Assert.EndsWith(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), navigation.Uri);
    }

    [Theory]
    [InlineData(NoticeKind.MentionedInRecordedDecision)]
    [InlineData(NoticeKind.MentionedYourTeamInRecordedDecision)]
    public void Opening_a_mention_in_a_Recorded_decision_goes_to_the_Decisions_tab_of_the_project(NoticeKind kind)
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [new InboxItemView(7, kind, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, DefaultServerAnswers.LAUNCH, "Omar Salem mentioned you in a decision recorded on Launch", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxPage.PathOf(InboxView.Activity, 7));

        Assert.Equal([7L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(ProjectLink.DecisionsPathOf(DefaultServerAnswers.LAUNCH), navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Omar Salem added you to the portfolio Hiring")]
    [InlineData("ar", "أضافك Omar Salem إلى المحفظة Hiring")]
    public void Opening_word_of_being_added_to_a_portfolio_goes_to_the_portfolio(string code, string text)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [new InboxItemView(8, NoticeKind.AddedToPortfolio, new PersonSummary(9, "Omar Salem", "omar@alnoor.example"), null, null, text, DefaultServerAnswers.POSTED, true, PortfolioId: 52)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Assert.Equal(text, Show(InboxPage.PathOf(InboxView.Activity)).Find("#inbox-open-8").TextContent.Trim());
        Show(InboxPage.PathOf(InboxView.Activity, 8));

        Assert.EndsWith(PortfolioLink.PathOf(52), navigation.Uri);
    }

    private void AnswerInbox(params InboxItemView[] items) =>
        DefaultServerAnswers.AnswerInbox(Server, items);

    private IRenderedComponent<InboxPage> Show(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Render<InboxPage>();
    }

    private static string TabName(IElement tab) => tab.QuerySelector("span.tab-name")!.TextContent;
}
