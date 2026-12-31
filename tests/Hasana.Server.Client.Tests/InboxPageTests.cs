using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Activity;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.Rules;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class InboxPageTests : LocalisedContextBase
{
    private static readonly DateOnly TOMORROW = new(2026, 12, 9);
    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED.AddHours(3));

    public InboxPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void Opening_a_message_that_stands_for_several_items_marks_each_seen()
    {
        UseLanguage("en");
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(InboxLink.PathOfMessage([1, 2, 3]));

        Render<InboxPage>();

        Assert.Equal([1L, 2L, 3L], Assert.Single(Server.Sent<IInboxService, long[]>(service => service.MarkItemsSeenAsync(default!, default))));
        Assert.Empty(Server.CallsTo<IInboxService>(service => service.MarkSeenAsync(0, default)));
    }

    [Fact]
    public void A_new_agent_connection_opens_the_connected_agents_page_and_is_seen()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [.. DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue),
                   new InboxItemView(4, NoticeKind.AgentConnected, new PersonSummary(1, "Huda", "huda@alnoor.example").AsActor(), null, null,
                       "Desk helper was connected to your account", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(InboxLink.PathOf(InboxView.Activity, 4));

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
            new InboxItemView(5, NoticeKind.DueDateExtendedPastRequested, new PersonSummary(1, "Huda", "huda@alnoor.example").AsActor(), null, null,
                "Waiting moved the Due date", DefaultServerAnswers.POSTED, true),
        ]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Empty(page.FindAll("#inbox-item-5 [data-initials]"));
    }

    [Theory]
    [InlineData("en", "\u2068Huda\u2069, \u2068سارة\u2069 and 2 others appreciated \u2068Sketch\u2069")]
    [InlineData("ar", "وصلك شكر على \u2068Sketch\u2069 من \u2068Huda\u2069، \u2068سارة\u2069 وشخصين آخرين")]
    public void Appreciations_show_every_giver_they_name_as_who(string code, string text)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), _ =>
        [
            new InboxItemView(5, NoticeKind.Appreciated, new PersonSummary(1, "Huda", "huda@alnoor.example").AsActor(), 21, 1, text, DefaultServerAnswers.POSTED, true) { Subject = "Sketch" },
        ]);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal(["\u2068Huda\u2069", "\u2068سارة\u2069"], page.FindAll("#inbox-item-5 .inbox-who").Select(who => who.TextContent));
        Assert.Equal("\u2068Sketch\u2069", page.Find("#inbox-item-5 .inbox-which").TextContent);
        Assert.Equal(text, string.Concat(page.FindAll("#inbox-item-5 .inbox-sentence span").Select(part => part.TextContent)));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void An_infected_file_shows_a_file_icon_in_place_of_a_persons_avatar(string code)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default), _ =>
        [
            new InboxItemView(6, NoticeKind.FileInfected, new PersonSummary(1, "Huda", "huda@alnoor.example").AsActor(), null, null,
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
        Assert.Equal(markSeen, page.Find("#mark-seen").TextContent.Trim());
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
        Assert.Equal(["inbox-item-1", "inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li[id]").Select(item => item.Id));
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
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.Activity, 3));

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
    public async Task Opening_an_item_that_came_after_the_page_loaded_reads_the_Inbox_again_opens_it_and_marks_it_seen()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All));
        AnswerInbox([.. DefaultServerAnswers.INBOX_ITEMS, DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 9 }]);

        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.All, 9)));

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal([9L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
    }

    [Fact]
    public async Task Opening_an_item_that_came_as_another_is_being_marked_seen_opens_it()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All));
        TaskCompletionSource<object?> marking = Server.Hold<IInboxService>(service => service.MarkSeenAsync(0, default));
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        await page.InvokeAsync(() => navigation.NavigateTo(InboxLink.PathOf(InboxView.All, 1)));
        AnswerInbox([.. DefaultServerAnswers.INBOX_ITEMS, DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 9, IsNew = false }]);

        await page.InvokeAsync(() => navigation.NavigateTo(InboxLink.PathOf(InboxView.All, 9)));
        await page.InvokeAsync(() => marking.SetResult(null));

        page.WaitForAssertion(() => Assert.Contains("task-row-open", page.Find("#inbox-item-9").ClassList));
    }

    [Fact]
    public void An_item_that_is_gone_is_looked_for_once_and_opens_nothing()
    {
        UseLanguage("en");
        int reads = 0;
        Server.Answer<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default), () =>
        {
            reads++;
            return [];
        });

        Assert.Empty(Show(InboxLink.PathOf(InboxView.All, 99)).FindAll("#task-pane"));

        Assert.Equal(1, reads);
    }

    [Fact]
    public void Opening_an_item_already_seen_marks_nothing()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.AssignedToMe, 2));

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

        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.Snoozed));

        Assert.Contains("Returns 3 hours from now", page.Find("#inbox-item-9 .snoozed-until").TextContent);
        Assert.Empty(page.FindAll("#snooze-9"));
        Assert.Single(page.FindAll("#archive-9"));
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), Array.Empty<InboxItemView>());
        page.Find("#restore-9").Click();
        Assert.Equal([new InboxRowPick(9, false)], Server.PutAway(service => service.RestoreRowsAsync(default!, default)));
        Assert.Empty(page.FindAll("#inbox-items"));
    }

    [Fact]
    public void An_archived_item_is_only_offered_its_way_back()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default),
            [DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 9 }]);

        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.Archived));

        Assert.Empty(page.FindAll("#snooze-9, #archive-9"));
        page.Find("#restore-9").Click();
        Assert.Equal([new InboxRowPick(9, false)], Server.PutAway(service => service.RestoreRowsAsync(default!, default)));
    }

    [Fact]
    public void An_item_shows_its_words_its_time_and_opens_its_task_at_the_Inboxs_own_address()
    {
        UseLanguage("en");

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        IElement link = page.Find("#inbox-item-1 a");
        Assert.Equal("\u2068Mona Al-Saud\u2069 assigned you \u2068Set up the rig\u2069", link.TextContent);
        Assert.Equal("/inbox?view=all&item=1", link.GetAttribute("href"));
        Assert.False(link.HasAttribute("dir"));
        Assert.Equal("an hour ago", page.Find("#inbox-item-1 time").TextContent);
    }

    [Fact]
    public void Picking_a_queue_lists_its_items()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        page.Find("#inbox-queue").Click();

        Services.GetRequiredService<NavigationManager>().NavigateTo(page.Find("#inbox-Activity").GetAttribute("href")!);

        Assert.Equal(["inbox-item-3"], page.FindAll("#inbox-items > li[id]").Select(item => item.Id));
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
        Assert.Equal(3, page.FindAll("#inbox-items > li[id]").Count);
    }

    [Fact]
    public void Marking_a_queue_seen_sends_only_that_queue()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.AssignedToMe));

        page.Find("#mark-seen").Click();

        Assert.Equal([InboxQueue.AssignedToMe], Server.Sent<IInboxService, InboxQueue>(service => service.MarkQueueSeenAsync(default, default)));
    }

    [Fact]
    public void An_archived_item_leaves_before_the_server_answers_and_comes_back_when_it_is_refused()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        TaskCompletionSource<object?> archiving = Server.Hold<IInboxService>(service => service.ArchiveRowsAsync(default!, default));

        page.Find("#archive-1").Click();

        Assert.Empty(page.FindAll("#inbox-item-1"));
        Assert.Equal(["1"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
        Assert.Equal("inbox-open-3", _elements.Focused[^1]);

        archiving.SetException(new RefusedException(Refusal.InboxItemChangedSince));

        page.WaitForElement("#inbox-item-1");
        Assert.NotEmpty(page.FindAll("[role=alert]"));
        Assert.Equal(["2"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
    }

    [Fact]
    public void Another_tab_shows_none_of_the_rows_of_the_one_before_while_it_is_read()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        TaskCompletionSource<IReadOnlyList<InboxItemView>> reading = Server.HoldNext<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default));

        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.Archived));

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#inbox-Archived").GetAttribute("aria-selected")));
        Assert.Empty(page.FindAll("#inbox-items"));

        reading.SetResult([DefaultServerAnswers.INBOX_ITEMS[1]]);

        page.WaitForElement("#inbox-item-2");
        Assert.Single(page.FindAll("#inbox-items > li[id]"));
    }

    [Fact]
    public void Archiving_an_item_sends_it_and_removes_its_row_and_badge()
    {
        UseLanguage("en");
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2]);
        page.Find("#archive-1").Click();

        Assert.Equal([new InboxRowPick(1, false)], Server.PutAway(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal(["inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li[id]").Select(item => item.Id));
        Assert.Equal(["1"], page.FindAll("#inbox-views [role=tab] .badge").Select(badge => badge.TextContent));
    }

    [Theory]
    [InlineData("en", "Archive all", "Archived 2 items. One still waits for your answer.")]
    [InlineData("ar", "أرشفة الكل", "أُرشف عنصران. بقي عنصر واحد ينتظر ردّك.")]
    public async Task Archiving_all_leaves_only_what_waits_for_an_answer_and_can_be_undone(string code, string archiveAll, string archived)
    {
        UseLanguage(code);
        List<UndoOffer> offers = [];
        Services.GetRequiredService<IUndoOffers>().Offered += Collect;
        InboxItemView asked = DefaultServerAnswers.INBOX_ITEMS[1] with { Kind = NoticeKind.ReviewRequested };
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0], asked, DefaultServerAnswers.INBOX_ITEMS[2]);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        Assert.Equal(archiveAll, page.Find("#archive-all").TextContent.Trim());

        AnswerInbox(asked);
        page.Find("#archive-all").Click();

        Assert.Equal([new InboxRowPick(1, false), new InboxRowPick(3, false)], Server.PutAway(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal(["inbox-item-2"], page.FindAll("#inbox-items > li[id]").Select(item => item.Id));
        Assert.True(page.Find("#archive-all").HasAttribute("disabled"));
        UndoOffer offer = Assert.Single(offers);
        Assert.Equal(archived, offer.Words);
        await page.InvokeAsync(offer.PutBack!);
        Assert.Equal([new InboxRowPick(1, false), new InboxRowPick(3, false)], Server.PutAway(service => service.RestoreRowsAsync(default!, default)));
        AssertFitsAPhone(page);
        return;

        void Collect(object? sender, UndoOffer made) => offers.Add(made);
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

        SnoozeInboxRowsForm sent = Assert.Single(Server.Sent<IInboxService, SnoozeInboxRowsForm>(service => service.SnoozeRowsAsync(default!, default)));
        Assert.Equal((new InboxRowPick(1, false), period), (Assert.Single(sent.Rows), sent.Period));
        Assert.Equal(["inbox-item-3", "inbox-item-2"], page.FindAll("#inbox-items > li[id]").Select(item => item.Id));
    }

    [Theory]
    [InlineData("en", InboxView.Activity, "Nothing in this queue.")]
    [InlineData("ar", InboxView.Activity, "لا شيء في هذه القائمة.")]
    [InlineData("en", InboxView.All, "Your Inbox is empty. What others ask of you or tell you arrives here.")]
    [InlineData("ar", InboxView.All, "لا شيء في الوارد. يصل إلى هنا ما يطلبه منك الآخرون أو يخبرونك به.")]
    public void An_empty_queue_or_Inbox_says_so(string code, InboxView view, string message)
    {
        UseLanguage(code);
        AnswerInbox();

        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(view));

        Assert.Equal(message, page.Find("p.text-muted").TextContent);
        Assert.Empty(page.FindAll("#inbox-views .badge"));
    }

    [Fact]
    public void A_refusal_from_the_server_shows_and_leaves_the_row()
    {
        UseLanguage("en");
        Server.Refuse<IInboxService>(service => service.ArchiveRowsAsync(default!, default), Refusal.UnknownInboxItem);
        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        page.Find("#archive-1").Click();

        Assert.Contains("no longer in your Inbox", page.Find("[role=alert]").TextContent);
        Assert.Equal(3, page.FindAll("#inbox-items > li[id]").Count);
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
                ? [new InboxItemView(5, NoticeKind.LeftTeam, new PersonSummary(9, "Omar Salem", "omar@alnoor.example").AsActor(), null, null, "Omar Salem left Art", DefaultServerAnswers.POSTED, true, TeamId: 1)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxLink.PathOf(InboxView.TeamIntake, 5));

        Assert.Equal([5L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(IntakeLink.PathOf(1), navigation.Uri);
    }

    [Fact]
    public void Opening_a_mention_in_a_Project_description_goes_to_the_Overview_of_the_project()
    {
        UseLanguage("en");
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [new InboxItemView(6, NoticeKind.MentionedInProject, new PersonSummary(9, "Omar Salem", "omar@alnoor.example").AsActor(), null, DefaultServerAnswers.LAUNCH, "Omar Salem mentioned you in the description of the project Launch", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxLink.PathOf(InboxView.Activity, 6));

        Assert.Equal([6L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), navigation.Uri);
    }

    [Theory]
    [InlineData("en", NoticeKind.StatusUpdateDue, InboxQueue.AssignedToMe, InboxView.AssignedToMe, "A status update for Launch is due")]
    [InlineData("ar", NoticeKind.StatusUpdateDue, InboxQueue.AssignedToMe, InboxView.AssignedToMe, "تحديث حالة المشروع Launch مستحق")]
    [InlineData("en", NoticeKind.StatusLate, InboxQueue.Activity, InboxView.Activity, "The status update for the project Launch is late")]
    [InlineData("ar", NoticeKind.StatusLate, InboxQueue.Activity, InboxView.Activity, "تأخر تحديث حالة المشروع Launch")]
    public void Opening_a_Status_update_notice_goes_to_the_Overview_of_the_project(string code, NoticeKind kind, InboxQueue queue, InboxView view, string text)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            asked => asked == queue
                ? [new InboxItemView(7, kind, new PersonSummary(9, "Omar Salem", "omar@alnoor.example").AsActor(), null, DefaultServerAnswers.LAUNCH, text, DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == asked).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Assert.Equal(text, Show(InboxLink.PathOf(view)).Find("#inbox-open-7").TextContent.Trim());
        Show(InboxLink.PathOf(view, 7));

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
                ? [new InboxItemView(7, kind, new PersonSummary(9, "Omar Salem", "omar@alnoor.example").AsActor(), null, DefaultServerAnswers.LAUNCH, "Omar Salem mentioned you in a decision recorded on Launch", DefaultServerAnswers.POSTED, true)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Show(InboxLink.PathOf(InboxView.Activity, 7));

        Assert.Equal([7L], Server.Sent<IInboxService, long>(service => service.MarkSeenAsync(0, default)));
        Assert.EndsWith(ProjectLink.DecisionsPathOf(DefaultServerAnswers.LAUNCH), navigation.Uri);
    }

    [Theory]
    [InlineData(NoticeKind.AgentConnected, null, null, "/connected-agents")]
    [InlineData(NoticeKind.SlackRefused, null, null, "/admin/slack")]
    [InlineData(NoticeKind.SlackLinkRefused, null, null, "/notice-channels")]
    [InlineData(NoticeKind.LeftTeam, null, null, "/teams/1/intake")]
    [InlineData(NoticeKind.FileInfected, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.CrawlFinished, null, null, "/admin/import")]
    [InlineData(NoticeKind.CrawlFailed, null, null, "/admin/import")]
    [InlineData(NoticeKind.ImportFinished, null, null, "/admin/import")]
    [InlineData(NoticeKind.ImportFailed, null, null, "/admin/import")]
    [InlineData(NoticeKind.MappingAwaitsSignOff, null, null, "/admin/import")]
    [InlineData(NoticeKind.MappingSentBack, null, null, "/admin/import")]
    [InlineData(NoticeKind.MentionedInProject, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedYourTeamInProject, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.NamedProjectOwner, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.AddedToProject, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedInStatusUpdate, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedYourTeamInStatusUpdate, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.ImportLinksFailed, null, null, "/admin/import")]
    [InlineData(NoticeKind.CommentedOnStatusUpdate, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedInStatusUpdateComment, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedYourTeamInStatusUpdateComment, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.StatusUpdateDue, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.StatusLate, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.MentionedInRecordedDecision, 2, null, "/projects/2?view=decisions")]
    [InlineData(NoticeKind.MentionedYourTeamInRecordedDecision, 2, null, "/projects/2?view=decisions")]
    [InlineData(NoticeKind.PastTargetFinish, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.AddedToPortfolio, null, 3, "/portfolios/3")]
    [InlineData(NoticeKind.AccessRequested, null, null, null)]
    [InlineData(NoticeKind.AccessGranted, 2, null, "/projects/2?view=overview")]
    [InlineData(NoticeKind.AccessGranted, null, 3, "/portfolios/3")]
    [InlineData(NoticeKind.AccessDeclined, null, null, null)]
    [InlineData(NoticeKind.FormFullToday, 2, null, "/projects/2/forms")]
    [InlineData(NoticeKind.TurnstileRefused, null, null, "/organisation-settings")]
    public void Opening_an_item_about_no_task_goes_to_the_place_of_its_kind(NoticeKind kind, int? projectId, int? portfolioId, string? address)
    {
        UseLanguage("en");
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 5, Kind = kind, TaskId = null, TeamId = 1, ProjectId = projectId, PortfolioId = portfolioId });
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        string opened = InboxLink.PathOf(InboxView.All, 5);

        Show(opened);

        Assert.EndsWith(address ?? opened, navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NoticeKind.RuleSkipsAction)]
    [InlineData(NoticeKind.RuleStopped)]
    public void Opening_an_item_about_a_broken_rule_goes_to_the_rule(NoticeKind kind)
    {
        UseLanguage("en");
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 5, Kind = kind, TaskId = null, ProjectId = 2, AboutRuleId = 9 });

        Show(InboxLink.PathOf(InboxView.All, 5));

        Assert.EndsWith(RuleLink.PathOf(RuleHolder.OfProject(2), 9), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2, "/teams/2/intake/rules/9")]
    [InlineData(null, "/my-tasks/rules/9")]
    public void Opening_an_item_about_a_broken_rule_of_an_Intake_or_of_My_Tasks_goes_to_the_rule(int? teamId, string address)
    {
        UseLanguage("en");
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 5, Kind = NoticeKind.RuleStopped, TaskId = null, ProjectId = null, TeamId = teamId, AboutRuleId = 9 });

        Show(InboxLink.PathOf(InboxView.All, 5));

        Assert.EndsWith(address, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NoticeKind.DueDateExtendedPastRequested, IconName.Pause)]
    [InlineData(NoticeKind.PullRequestApproved, IconName.Link)]
    [InlineData(NoticeKind.PullRequestChangesRequested, IconName.Link)]
    [InlineData(NoticeKind.PullRequestClosed, IconName.Link)]
    [InlineData(NoticeKind.FileInfected, IconName.File)]
    [InlineData(NoticeKind.ExpectedFileInfected, IconName.File)]
    [InlineData(NoticeKind.CrawlFinished, IconName.Archive)]
    [InlineData(NoticeKind.CrawlFailed, IconName.Archive)]
    [InlineData(NoticeKind.ImportFinished, IconName.Archive)]
    [InlineData(NoticeKind.ImportFailed, IconName.Archive)]
    [InlineData(NoticeKind.MappingAwaitsSignOff, IconName.Archive)]
    [InlineData(NoticeKind.MappingSentBack, IconName.Archive)]
    [InlineData(NoticeKind.ImportLinksFailed, IconName.Archive)]
    public void A_notice_shows_the_icon_of_its_kind_in_place_of_a_persons_avatar(NoticeKind kind, IconName expected)
    {
        UseLanguage("en");
        AnswerInbox(ItemAbout(6, kind));

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        IRenderedComponent<Icon> icon = Render<Icon>(parameters => parameters.Add(shown => shown.Name, expected));
        Assert.Equal(icon.Find("svg").InnerHtml, page.Find("#inbox-item-6 .avatar-initials svg").InnerHtml);
    }

    [Theory]
    [InlineData(NoticeKind.NamedGoalOwner)]
    [InlineData(NoticeKind.MentionedInGoal)]
    [InlineData(NoticeKind.MentionedYourTeamInGoal)]
    [InlineData(NoticeKind.AddedToGoal)]
    [InlineData(NoticeKind.GoalClosed)]
    [InlineData(NoticeKind.GoalReopened)]
    [InlineData(NoticeKind.GoalStatusUpdateDue)]
    [InlineData(NoticeKind.GoalPeriodEnding)]
    [InlineData(NoticeKind.GoalPeriodEndingWithUpdateDue)]
    [InlineData(NoticeKind.MentionedInGoalStatusUpdate)]
    [InlineData(NoticeKind.MentionedYourTeamInGoalStatusUpdate)]
    [InlineData(NoticeKind.AccessGranted)]
    public void Opening_an_item_about_a_goal_goes_to_the_goal(NoticeKind kind)
    {
        UseLanguage("en");
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 5, Kind = kind, TaskId = null, ProjectId = null, GoalId = DefaultServerAnswers.GROWTH });

        Show(InboxLink.PathOf(InboxView.All, 5));

        Assert.EndsWith(GoalLink.PathOf(DefaultServerAnswers.GROWTH), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Omar Salem added you to the portfolio Hiring")]
    [InlineData("ar", "أضافك Omar Salem إلى المحفظة Hiring")]
    public void Opening_word_of_being_added_to_a_portfolio_goes_to_the_portfolio(string code, string text)
    {
        UseLanguage(code);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.Activity
                ? [new InboxItemView(8, NoticeKind.AddedToPortfolio, new PersonSummary(9, "Omar Salem", "omar@alnoor.example").AsActor(), null, null, text, DefaultServerAnswers.POSTED, true, PortfolioId: 52)]
                : DefaultServerAnswers.INBOX_ITEMS.Where(item => InboxItem.QueueOf(item.Kind, default) == queue).ToArray());
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Assert.Equal(text, Show(InboxLink.PathOf(InboxView.Activity)).Find("#inbox-open-8").TextContent.Trim());
        Show(InboxLink.PathOf(InboxView.Activity, 8));

        Assert.EndsWith(PortfolioLink.PathOf(52), navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Due tomorrow", "No longer waiting for you", "and 2 more")]
    [InlineData("ar", "الموعد: غدًا", "لم يعد بانتظارك", "وطلبان آخران")]
    public void An_item_shows_what_is_asked_when_it_is_due_how_many_more_and_when_it_no_longer_waits(string code, string due, string settled, string more)
    {
        UseLanguage(code);
        AnswerInbox(
            ItemAbout(1, NoticeKind.ReviewRequested) with { Asked = "API spec", Note = "Look at the errors first", Standing = new InboxItemStanding(TOMORROW, MoreCount: 2) },
            ItemAbout(2, NoticeKind.DecisionRequested) with { Asked = "هل نطلق الميزة الآن؟", Note = "No longer needed", Standing = new InboxItemStanding(IsSettled: true) },
            ItemAbout(3, NoticeKind.MentionedYou));

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal("API spec", page.Find("#inbox-item-1 .item-asked").TextContent);
        Assert.Equal("Look at the errors first", page.Find("#inbox-item-1 .item-note").TextContent);
        Assert.Empty(page.FindAll("#inbox-item-2 .item-note"));
        Assert.Equal(due, page.Find("#inbox-item-1 .due-when").TextContent);
        Assert.Equal(more, page.Find("#inbox-item-1 .item-more").TextContent);
        Assert.Empty(page.FindAll("#inbox-item-1 .item-settled"));
        Assert.Equal("هل نطلق الميزة الآن؟", page.Find("#inbox-item-2 .item-asked").TextContent);
        Assert.Equal("هل نطلق الميزة الآن؟", page.Find("#inbox-item-2 .item-asked").GetAttribute("title"));
        Assert.Equal("auto", page.Find("#inbox-item-2 .item-asked").GetAttribute("dir"));
        Assert.Empty(page.Find("#inbox-item-2 .item-asked").Children);
        Assert.Equal(settled, page.Find("#inbox-item-2 .item-settled").TextContent);
        Assert.Empty(page.FindAll("#inbox-item-2 .item-more"));
        Assert.Empty(page.FindAll("#inbox-item-3 .item-asked, #inbox-item-3 .item-settled, #inbox-item-3 .due-when, #inbox-item-3 .item-more"));
        Assert.Empty(Server.CallsTo<IMyWorkService>(service => service.GetMyTasksAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "From 10 Dec to 13 Dec", "From no due date to 13 Dec", "From 10 Dec to no due date", "No longer needs fixing")]
    [InlineData("ar", "من 10 ديسمبر إلى 13 ديسمبر", "كان بدون تاريخ استحقاق وأصبح 13 ديسمبر", "كان 10 ديسمبر وأصبح بدون تاريخ استحقاق", "لم تعد تحتاج إلى إصلاح")]
    public void An_item_shows_the_dates_a_Due_date_moved_between_and_that_a_rule_works_again(string code, string moved, string set, string cleared, string mended)
    {
        UseLanguage(code);
        DateOnly from = new(2026, 12, 10);
        DateOnly to = new(2026, 12, 13);
        AnswerInbox(
            ItemAbout(1, NoticeKind.DueDateChanged) with { DueDateMove = new DateMove(from, to) },
            ItemAbout(2, NoticeKind.DueDateChanged) with { DueDateMove = new DateMove(null, to) },
            ItemAbout(3, NoticeKind.DueDateChanged) with { DueDateMove = new DateMove(from, null) },
            ItemAbout(4, NoticeKind.RuleStopped) with { TaskId = null, Standing = new InboxItemStanding(IsSettled: true) });

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal([moved, set, cleared], page.FindAll(".item-dates").Select(words => words.TextContent));
        Assert.Equal(mended, page.Find("#inbox-item-4 .item-settled").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No longer needs fixing")]
    [InlineData("ar", "لم تعد تحتاج إلى إصلاح")]
    public void An_item_about_a_Daily_check_opens_its_settings_and_says_when_it_was_repaired(string code, string mended)
    {
        UseLanguage(code);
        AnswerInbox(ItemAbout(4, NoticeKind.DailyCheckBroken) with { TaskId = null, DailyCheckId = 5, Standing = new InboxItemStanding(IsSettled: true) });

        Assert.Equal(mended, Render<InboxPage>().Find("#inbox-item-4 .item-settled").TextContent);

        Show(InboxLink.PathOf(InboxView.Activity, 4));
        Assert.EndsWith("/admin/slack?check=5", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "No longer waiting for you", "No longer late", "2 items no longer wait for anything.", "Archive them")]
    [InlineData("ar", "لم يعد بانتظارك", "لم يعد متأخرًا", "عنصران لم يعودا ينتظران شيئًا.", "أرشفتها")]
    public void What_is_dealt_with_is_dimmed_and_archived_together_and_the_rest_stays(string code, string settled, string noLongerLate, string offer, string archive)
    {
        UseLanguage(code);
        InboxItemView waiting = ItemAbout(3, NoticeKind.DecisionRequested);
        AnswerInbox(
            ItemAbout(1, NoticeKind.ReviewRequested) with { Standing = new InboxItemStanding(IsSettled: true) },
            ItemAbout(2, NoticeKind.StatusLate) with { TaskId = null, Standing = new InboxItemStanding(IsSettled: true) },
            waiting);

        IRenderedComponent<InboxPage> page = Render<InboxPage>();

        Assert.Equal([settled, noLongerLate], page.FindAll(".is-settled .item-settled").Select(words => words.TextContent));
        Assert.DoesNotContain("is-settled", page.Find("#inbox-item-3").ClassList);
        Assert.Equal(offer, page.Find("#settled-items > span").TextContent);
        Assert.Equal(archive, page.Find("#archive-settled").TextContent.Trim());
        AssertFitsAPhone(page);

        AnswerInbox(waiting);
        page.Find("#archive-settled").Click();

        Assert.Equal([new InboxRowPick(1, false), new InboxRowPick(2, false)], Server.PutAway(service => service.ArchiveRowsAsync(default!, default)));
        Assert.Equal(["inbox-item-3"], RowIds(page));
        Assert.Empty(page.FindAll("#settled-items"));
    }

    [Fact]
    public void A_single_item_dealt_with_is_not_offered_to_be_archived()
    {
        AnswerInbox(ItemAbout(1, NoticeKind.ReviewRequested) with { Standing = new InboxItemStanding(IsSettled: true) }, ItemAbout(2, NoticeKind.DecisionRequested));

        Assert.Empty(Render<InboxPage>().FindAll("#settled-items"));
    }

    [Theory]
    [InlineData("en", 1, "and 1 more")]
    [InlineData("en", 2, "and 2 more")]
    [InlineData("en", 11, "and 11 more")]
    [InlineData("ar", 1, "وطلب آخر")]
    [InlineData("ar", 2, "وطلبان آخران")]
    [InlineData("ar", 3, "و3 طلبات أخرى")]
    [InlineData("ar", 10, "و10 طلبات أخرى")]
    [InlineData("ar", 11, "و11 طلبًا آخر")]
    [InlineData("ar", 100, "و100 طلب آخر")]
    public void How_many_more_wait_is_worded_for_the_count(string code, int count, string more)
    {
        UseLanguage(code);
        AnswerInbox(ItemAbout(1, NoticeKind.ReviewRequested) with { Asked = "API spec", Standing = new InboxItemStanding(TOMORROW, MoreCount: count) });

        Assert.Equal(more, Render<InboxPage>().Find("#inbox-item-1 .item-more").TextContent);
    }

    [Fact]
    public async Task Rows_follow_live_when_their_task_changes()
    {
        UseLanguage("en");
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        InboxItemView waiting = ItemAbout(1, NoticeKind.DecisionRequested) with { Asked = "Ship today?", Standing = new InboxItemStanding(TOMORROW) };
        AnswerInbox(waiting);
        IRenderedComponent<InboxPage> page = RenderSignedInAt(InboxLink.PathOf(InboxView.All));
        Assert.Equal("Due tomorrow", page.Find("#inbox-item-1 .due-when").TextContent);

        AnswerInbox(waiting with { Standing = new InboxItemStanding(IsSettled: true) });
        await page.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Task, waiting.TaskId!.Value)));

        Assert.Equal("No longer waiting for you", page.Find("#inbox-item-1 .item-settled").TextContent);
        Assert.Empty(page.FindAll("#inbox-item-1 .due-when"));
    }

    [Fact]
    public void Items_stay_in_place_as_they_are_seen_until_the_view_is_opened_again()
    {
        IRenderedComponent<InboxPage> page = Render<InboxPage>();
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { IsNew = false }, DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2]);

        page.Find("#mark-seen").Click();

        Assert.Equal(["inbox-item-1", "inbox-item-3", "inbox-item-2"], RowIds(page));
        Assert.Equal(["inbox-item-3", "inbox-item-1", "inbox-item-2"], RowIds(Render<InboxPage>()));
    }

    [Fact]
    public void The_pane_leads_to_the_next_item_and_stops_at_the_last()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 1));
        Assert.Equal(InboxLink.PathOf(InboxView.All, 3), page.Find("#next-item").GetAttribute("href"));

        page.Find("#next-item").Click();
        page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.All, 3)));
        page.WaitForAssertion(() => Assert.Equal("next-item", _elements.Focused[^1]));

        page.Find("#next-item").Click();
        page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.All, 2)));
        page.WaitForAssertion(() => Assert.Equal("close-task", _elements.Focused[^1]));
        Assert.Empty(page.FindAll("#next-item"));
    }

    [Fact]
    public async Task Answering_the_open_item_offers_the_next_even_when_a_live_update_settled_it_first()
    {
        AnswerInbox(ItemAbout(1, NoticeKind.ReviewRequested) with { Standing = new InboxItemStanding(IsSettled: true) }, ItemAbout(2, NoticeKind.DecisionRequested));
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 1));
        Assert.Single(page.FindAll("#inbox-item-1 .item-settled"));

        await page.InvokeAsync(() => page.FindComponent<TaskPane>().Instance.OnChanged.InvokeAsync());

        Assert.Equal("next-item", _elements.Focused[^1]);
    }

    [Fact]
    public void Archiving_the_open_item_opens_the_next_and_moves_focus_to_its_row()
    {
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 1));

        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[1], DefaultServerAnswers.INBOX_ITEMS[2]);
        page.Find("#archive-1").Click();

        Assert.EndsWith(InboxLink.PathOf(InboxView.All, 3), Services.GetRequiredService<NavigationManager>().Uri);
        page.WaitForAssertion(() => Assert.Equal("inbox-open-3", _elements.Focused[^1]));
    }

    [Fact]
    public void Archiving_the_last_item_while_it_is_open_closes_its_pane()
    {
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0]);
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 1));

        AnswerInbox();
        page.Find("#archive-1").Click();

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.EndsWith(InboxLink.PathOf(InboxView.All), Services.GetRequiredService<NavigationManager>().Uri);
        page.WaitForAssertion(() => Assert.Equal("inbox-All", _elements.Focused[^1]));
    }

    [Fact]
    public void A_refused_archive_of_the_open_item_leaves_it_open()
    {
        Server.Refuse<IInboxService>(service => service.ArchiveRowsAsync(default!, default), Refusal.UnknownInboxItem);
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 1));

        page.Find("#archive-1").Click();

        Assert.EndsWith(InboxLink.PathOf(InboxView.All, 1), Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "Nothing is waiting in:")]
    [InlineData("ar", "لا شيء ينتظر في:")]
    public async Task The_Intake_view_shows_requests_first_names_quiet_teams_and_follows_the_Intake_live(string code, string quiet)
    {
        UseLanguage(code);
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(team => new TeamRights(null, team.Id == DefaultServerAnswers.ART ? TeamRight.Dispatch : TeamRight.None)));

        IRenderedComponent<InboxPage> page = RenderSignedInAt(InboxLink.PathOf(InboxView.Intake));

        Assert.Equal(["intake-team-1"], page.FindAll(".intake-group").Select(group => group.Id));
        Assert.Equal(quiet, page.Find("#intake-quiet > span").TextContent);
        Assert.Equal(IntakeLink.PathOf(2), page.Find("#intake-quiet a").GetAttribute("href"));
        AssertFitsAPhone(page);

        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [DefaultServerAnswers.INTAKE_GROUPS[1]]);
        await page.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Intake, 1)));

        Assert.Empty(page.FindAll(".intake-group, #intake-quiet"));
        Assert.NotEmpty(page.Find("#intake-empty").TextContent);
    }

    [Theory]
    [InlineData(NoticeKind.ProjectDescriptionReplaced, 2, null, null, null, "/projects/2?view=overview&replaced=5")]
    [InlineData(NoticeKind.GoalDescriptionReplaced, null, 4, null, null, "/goals/4?replaced=5")]
    [InlineData(NoticeKind.TemplateDescriptionReplaced, null, null, 6, null, "/project-templates/6?replaced=5")]
    [InlineData(NoticeKind.TemplateDescriptionReplaced, null, null, 6, 7, "/project-templates/6/task-templates/7?replaced=5")]
    [InlineData(NoticeKind.TemplateDescriptionReplaced, 2, null, null, 7, "/projects/2/task-templates/7?replaced=5")]
    public void Opening_word_of_a_replaced_description_goes_to_its_page_with_the_replaced_text(NoticeKind kind, int? projectId, int? goalId, int? projectTemplateId, int? taskTemplateId, string address)
    {
        UseLanguage("en");
        AnswerInbox(DefaultServerAnswers.INBOX_ITEMS[0] with { Id = 5, Kind = kind, TaskId = null, ProjectId = projectId, GoalId = goalId, ProjectTemplateId = projectTemplateId, TaskTemplateId = taskTemplateId });

        Show(InboxLink.PathOf(InboxView.All, 5));

        Assert.EndsWith(address, Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void Opening_word_of_a_replaced_task_description_shows_the_replaced_text_over_the_task()
    {
        IRenderedComponent<InboxPage> page = ShowReplacedTask();

        Assert.Contains("inbox-replaced-text", _elements.OpenedDialogs);
        Assert.NotNull(page.Find("#close-task"));
    }

    [Fact]
    public void Clicking_the_same_row_again_shows_the_replaced_text_that_was_closed_once_more()
    {
        IRenderedComponent<InboxPage> page = ShowReplacedTask();

        page.Find("#inbox-replaced-text").TriggerEvent("onclose", EventArgs.Empty);
        Assert.Empty(page.FindAll("#inbox-replaced-text"));
        Assert.NotNull(page.Find("#close-task"));
        page.Find("#inbox-items a.row-link").Click();

        page.WaitForAssertion(() => Assert.Equal("Mine", page.Find("#inbox-replaced-text del").TextContent));
        Assert.Equal(2, _elements.OpenedDialogs.Count(id => id == "inbox-replaced-text"));
    }

    /// <summary>The Inbox opened on word of a replaced task description, whose replaced text shows.</summary>
    private IRenderedComponent<InboxPage> ShowReplacedTask()
    {
        UseLanguage("en");
        AnswerInbox(ItemAbout(6, NoticeKind.DescriptionReplaced));
        Server.Answer<IInboxService, ReplacedText>(service => service.GetReplacedTextAsync(0, default),
            new ReplacedText("Omar replaced words", DefaultServerAnswers.POSTED, new DescriptionDiff([new DiffLine(DiffKind.Removed, [new DiffPart(DiffKind.Removed, "Mine")])])));
        IRenderedComponent<InboxPage> page = Show(InboxLink.PathOf(InboxView.All, 6));
        page.WaitForAssertion(() => Assert.Equal("Mine", page.Find("#inbox-replaced-text del").TextContent));
        return page;
    }

    private static InboxItemView ItemAbout(long id, NoticeKind kind) => DefaultServerAnswers.INBOX_ITEMS[0] with { Id = id, TaskId = 20 + id, Kind = kind };

    private static IEnumerable<string?> RowIds(IRenderedComponent<InboxPage> page) => page.FindAll("#inbox-items > li[id]").Select(item => item.Id);

    private IRenderedComponent<InboxPage> RenderSignedInAt(string path)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return RenderSignedIn<InboxPage>(DefaultServerAnswers.ADMIN);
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
