using System.Globalization;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class InboxTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const char ISOLATE_START = '\u2068';
    private const char ISOLATE_END = '\u2069';

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private IInboxService _hudaInbox = null!;
    private ICommentService _monaComments = null!;
    private long _art;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _hudaInbox = _workspace.Server.Api<IInboxService>(_huda.Browser);
        _monaComments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", _art), "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Assigning_a_task_puts_it_in_the_assignees_Assigned_to_me_queue_worded_in_their_language()
    {
        await _mona.AssignAsync(_task, _huda.Id);

        InboxItemView english = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ARABIC, Ct);
        InboxItemView arabic = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        Assert.Equal(($"{Isolated("Mona Al-Saud")} assigned you {Isolated("Sketch the hero")}", NoticeKind.Assigned, _task, "Mona Al-Saud"), (english.Text, english.Kind, english.TaskId, english.Actor.Name));
        Assert.Equal("Sketch the hero", english.Subject);
        Assert.Equal($"أُسندت إليك المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", arabic.Text);
        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task Notices_are_worded_in_the_language_the_page_is_shown_in_not_the_saved_one()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        IInboxService page = _workspace.Server.Api<IInboxService>(_huda.Browser, new PageLanguageHandler());
        CultureInfo shown = CultureInfo.CurrentUICulture;
        InboxItemView arabic;
        InboxItemView english;
        try
        {
            await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ENGLISH, Ct);
            CultureInfo.CurrentUICulture = Language.ARABIC.CreateCulture();
            arabic = Assert.Single(await page.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
            await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ARABIC, Ct);
            CultureInfo.CurrentUICulture = Language.ENGLISH.CreateCulture();
            english = Assert.Single(await page.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        }
        finally
        {
            CultureInfo.CurrentUICulture = shown;
        }

        Assert.Equal($"أُسندت إليك المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", arabic.Text);
        Assert.Equal($"{Isolated("Mona Al-Saud")} assigned you {Isolated("Sketch the hero")}", english.Text);
    }

    [Theory]
    [InlineData("fr-FR", "ar")]
    [InlineData("fr-FR", "en")]
    [InlineData("not a language", "ar")]
    [InlineData("fr, ar;q=0", "en")]
    [InlineData("fr, en;q=0", "ar")]
    public async Task A_page_in_no_listed_language_gets_notices_in_the_saved_language(string acceptLanguage, string saved)
    {
        await _mona.AssignAsync(_task, _huda.Id);
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.Find(saved)!, Ct);

        InboxItemView item = Assert.Single(await _workspace.Server.Api<IInboxService>(_huda.Browser, new AcceptingHandler(acceptLanguage)).GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        Assert.Equal(saved == "ar"
            ? $"أُسندت إليك المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}"
            : $"{Isolated("Mona Al-Saud")} assigned you {Isolated("Sketch the hero")}", item.Text);
    }

    [Fact]
    public async Task Assigning_yourself_or_the_same_person_again_tells_nobody_new()
    {
        await _mona.AssignAsync(_task, _mona.Id);
        await _mona.AssignAsync(_task, _huda.Id);
        await _mona.AssignAsync(_task, _huda.Id);

        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task A_comment_mentioning_a_person_tells_them_once_in_their_Activity_queue_in_their_language_and_not_its_author()
    {
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ARABIC, Ct);

        await CommentAsync($"[@x](hasana:person/{_huda.Id}) and [@y](hasana:person/{_huda.Id}) and [@me](hasana:person/{_mona.Id})");

        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(($"تمت الإشارة إليك في تعليق على المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", NoticeKind.MentionedYou), (item.Text, item.Kind));
        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_mention_in_English_names_the_author_and_the_task()
    {
        await CommentAsync($"[@x](hasana:person/{_huda.Id})");

        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));

        Assert.Equal(($"{Isolated("Mona Al-Saud")} mentioned you in a comment on {Isolated("Sketch the hero")}", _task), (item.Text, item.TaskId));
    }

    [Fact]
    public async Task Mentioning_a_team_tells_its_lead_and_Dispatchers_but_not_its_members_or_the_leads_above()
    {
        (long design, TestWorkspace.Member lead, TestWorkspace.Member dispatcher, TestWorkspace.Member member, TestWorkspace.Member above) = await DesignTeamAsync();

        await CommentAsync($"[Design](hasana:team/{design}) [Design again](hasana:team/{design})");

        InboxItemView leadItem = Assert.Single(await InboxOf(lead).GetItemsAsync(InboxQueue.Activity, Ct));
        InboxItemView dispatcherItem = Assert.Single(await InboxOf(dispatcher).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(($"{Isolated("Mona Al-Saud")} mentioned your team {Isolated("Design")} in a comment on {Isolated("Sketch the hero")}", NoticeKind.MentionedYourTeam), (leadItem.Text, leadItem.Kind));
        Assert.Equal($"تمت الإشارة إلى فريقك {Isolated("Design")} في تعليق على المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", dispatcherItem.Text);
        Assert.Empty(await InboxOf(member).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Empty(await InboxOf(above).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_lead_named_and_whose_team_is_mentioned_too_is_told_once_as_named_and_an_author_who_leads_the_team_is_not_told()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new Application.Teams.MembershipForm { TeamId = _art, PersonId = _mona.Id, Role = TeamRole.Dispatcher }, Ct);

        await CommentAsync($"[Art](hasana:team/{_art}) [@x](hasana:person/{lead.Id})");

        InboxItemView item = Assert.Single(await InboxOf(lead).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(NoticeKind.MentionedYou, item.Kind);
        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_queue_badge_counts_only_new_items_and_marking_a_queue_seen_clears_it_without_removing_items()
    {
        long second = await _mona.QuickAddAsync((await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId, "Colour the hero");
        await _mona.AssignAsync(_task, _huda.Id);
        await _mona.AssignAsync(second, _huda.Id);
        await CommentAsync($"[@x](hasana:person/{_huda.Id})");

        Assert.Equal([(InboxQueue.AssignedToMe, 2), (InboxQueue.TeamIntake, 0), (InboxQueue.ReviewsForMe, 0), (InboxQueue.WaitingOnOthers, 0), (InboxQueue.Activity, 1)], Counts(await _hudaInbox.GetQueuesAsync(Ct)));
        await _hudaInbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);

        Assert.Equal([(InboxQueue.AssignedToMe, 0), (InboxQueue.TeamIntake, 0), (InboxQueue.ReviewsForMe, 0), (InboxQueue.WaitingOnOthers, 0), (InboxQueue.Activity, 1)], Counts(await _hudaInbox.GetQueuesAsync(Ct)));
        IReadOnlyList<InboxItemView> kept = await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct);
        Assert.Equal([false, false], kept.Select(item => item.IsNew));
        Assert.Equal([second, _task], kept.Select(item => item.TaskId));
        Assert.True((await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Single().IsNew);

        long third = await _mona.QuickAddAsync((await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId, "Ink the hero");
        await _mona.AssignAsync(third, _huda.Id);

        Assert.Equal([(InboxQueue.AssignedToMe, 1), (InboxQueue.TeamIntake, 0), (InboxQueue.ReviewsForMe, 0), (InboxQueue.WaitingOnOthers, 0), (InboxQueue.Activity, 1)], Counts(await _hudaInbox.GetQueuesAsync(Ct)));
    }

    [Fact]
    public async Task Marking_a_queue_seen_leaves_other_peoples_items_new()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        await CommentAsync($"[@x](hasana:person/{_huda.Id}) [@y](hasana:person/{sara.Id})");

        await _hudaInbox.MarkQueueSeenAsync(InboxQueue.Activity, Ct);

        Assert.Equal(1, (await InboxOf(sara).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.Activity).NewCount);
    }

    [Fact]
    public async Task A_snoozed_item_leaves_its_queue_and_badge_until_the_snooze_ends_when_it_returns_as_new()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        await _hudaInbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await _hudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = item.Id, Period = SnoozePeriod.OneDay }, Ct);

        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(23));
        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        InboxItemView back = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal((item.Id, true), (back.Id, back.IsNew));
        Assert.Equal(1, Counts(await _hudaInbox.GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.AssignedToMe).NewCount);
    }

    [Fact]
    public async Task Live_updates_tell_the_recipient_when_a_snooze_ends()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member huda = await workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Member));
        IInboxService inbox = workspace.Server.Api<IInboxService>(huda.Browser);
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch");
        await mona.AssignAsync(task, huda.Id);
        long itemId = Assert.Single(await inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id;
        await inbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = itemId, Period = SnoozePeriod.ThreeHours }, Ct);
        ChangeSignal signal = new();
        IChangeFeed feed = workspace.Server.ChangeFeed(huda.Browser);
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, huda.Id), signal.SignalAsync);
        await signal.AssertNoneAsync();

        workspace.Server.Clock.Advance(TimeSpan.FromHours(3));
        Task arrived = signal.WaitAsync();
        while (!arrived.IsCompleted)
        {
            workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        await arrived;
    }

    [Theory]
    [InlineData(SnoozePeriod.ThreeHours, 3)]
    [InlineData(SnoozePeriod.OneDay, 24)]
    [InlineData(SnoozePeriod.OneWeek, 168)]
    public async Task Each_snooze_period_keeps_an_item_away_for_its_length(SnoozePeriod period, int hours)
    {
        await _mona.AssignAsync(_task, _huda.Id);
        long itemId = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;

        await _hudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = itemId, Period = period }, Ct);

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(hours - 1));
        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task An_archived_item_leaves_its_queue_and_badge_for_good()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await _hudaInbox.ArchiveAsync(item.Id, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(30));

        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal([(InboxQueue.AssignedToMe, 0), (InboxQueue.TeamIntake, 0), (InboxQueue.ReviewsForMe, 0), (InboxQueue.WaitingOnOthers, 0), (InboxQueue.Activity, 0)], Counts(await _hudaInbox.GetQueuesAsync(Ct)));
    }

    [Fact]
    public async Task Snoozed_and_archived_items_are_listed_apart_and_restoring_one_puts_it_back_in_its_queue()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        await CommentAsync($"[@x](hasana:person/{_huda.Id})");
        long assigned = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;
        long mentioned = (await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Single().Id;

        await _hudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = assigned, Period = SnoozePeriod.OneDay }, Ct);
        await _hudaInbox.ArchiveAsync(mentioned, Ct);

        InboxItemView away = Assert.Single(await _hudaInbox.GetSnoozedAsync(Ct));
        Assert.Equal((assigned, _workspace.Server.Clock.GetUtcNow().AddDays(1)), (away.Id, away.SnoozedUntil));
        Assert.Equal([mentioned], (await _hudaInbox.GetArchivedAsync(Ct)).Select(item => item.Id));
        Assert.Empty(await InboxOf(_mona).GetSnoozedAsync(Ct));
        Assert.Empty(await InboxOf(_mona).GetArchivedAsync(Ct));
        await _hudaInbox.RestoreAsync(assigned, Ct);
        await _hudaInbox.RestoreAsync(mentioned, Ct);
        Assert.Equal([assigned], (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Select(item => item.Id));
        Assert.Equal([mentioned], (await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).Select(item => item.Id));
        Assert.Empty(await _hudaInbox.GetSnoozedAsync(Ct));
        Assert.Empty(await _hudaInbox.GetArchivedAsync(Ct));
    }

    [Fact]
    public async Task A_snooze_that_ended_leaves_the_snoozed_list()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        long item = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;
        await _hudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = item, Period = SnoozePeriod.ThreeHours }, Ct);

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(3));

        Assert.Empty(await _hudaInbox.GetSnoozedAsync(Ct));
    }

    [Fact]
    public async Task Marking_one_item_seen_leaves_the_others_new_and_nobody_marks_or_restores_another_persons_item()
    {
        long second = await _mona.QuickAddAsync((await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId, "Ink the hero");
        await _mona.AssignAsync(_task, _huda.Id);
        await _mona.AssignAsync(second, _huda.Id);
        long seen = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single(item => item.TaskId == _task).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).MarkSeenAsync(seen, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).RestoreAsync(seen, Ct));
        await _hudaInbox.MarkSeenAsync(seen, Ct);

        Assert.Equal([(second, true), (_task, false)], (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).OrderByDescending(item => item.IsNew).Select(item => (item.TaskId, item.IsNew)));
    }

    [Fact]
    public async Task Nobody_snoozes_or_archives_another_persons_item_or_one_that_does_not_exist()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        long itemId = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).ArchiveAsync(itemId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).SnoozeAsync(new SnoozeInboxItemForm { ItemId = itemId, Period = SnoozePeriod.OneDay }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => _hudaInbox.ArchiveAsync(TestWorkspace.UNKNOWN_ID, Ct));
        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task An_item_about_a_task_its_recipient_may_not_read_is_neither_listed_nor_counted_nor_changed_until_they_may_read_it()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignAsync(secretTask, _huda.Id);
        long itemId = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;
        await _mona.AssignAsync(secretTask, _mona.Id);
        await _huda.Followers.UnfollowTaskAsync(secretTask, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _huda.Id, Ct);

        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal(0, Counts(await _hudaInbox.GetQueuesAsync(Ct)).Sum(queue => queue.NewCount));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => _hudaInbox.ArchiveAsync(itemId, Ct));
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _huda.Id }, Ct);

        Assert.Equal(secretTask, Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).TaskId);
    }

    [Fact]
    public async Task An_item_links_to_the_project_the_recipient_reads_the_task_in()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long open = await _mona.CreateProjectAsync("Public board", _art);
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = secretTask, ProjectId = open }, Ct);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await _monaComments.AddCommentAsync(new NewCommentForm { TaskId = secretTask, Body = $"[@x](hasana:person/{omar.Id})" }, Ct);
        await _monaComments.AddCommentAsync(new NewCommentForm { TaskId = secretTask, Body = $"[@x](hasana:person/{_huda.Id})" }, Ct);

        Assert.Equal(open, Assert.Single(await InboxOf(omar).GetItemsAsync(InboxQueue.Activity, Ct)).ProjectId);
        Assert.Equal(secret, Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct)).ProjectId);
    }

    [Fact]
    public async Task An_item_about_a_task_that_no_project_page_shows_is_still_listed_and_counted_and_marked_seen_without_a_project()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignAsync(secretTask, _huda.Id);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.TaskHomes.Where(home => home.TaskId == secretTask).ExecuteDeleteAsync(Ct);

        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
        Assert.Equal(secretTask, item.TaskId);
        Assert.Null(item.ProjectId);
        Assert.Equal(1, Counts(await _hudaInbox.GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.AssignedToMe).NewCount);
        await _hudaInbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        Assert.Equal(0, Counts(await _hudaInbox.GetQueuesAsync(Ct)).Sum(queue => queue.NewCount));
    }

    [Fact]
    public async Task Snoozing_for_a_period_that_is_not_one_of_the_periods_is_refused()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        long itemId = (await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Single().Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSnoozePeriod, () => _hudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = itemId, Period = (SnoozePeriod)42 }, Ct));

        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));
    }

    [Fact]
    public async Task A_mention_in_a_deleted_comment_leaves_the_Inbox_and_returns_when_the_comment_is_restored()
    {
        long comment = await CommentAsync($"[@x](hasana:person/{_huda.Id})");

        await _monaComments.DeleteCommentAsync(comment, Ct);
        Assert.Empty(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        await _monaComments.RestoreCommentAsync(comment, Ct);

        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_description_mentioning_a_person_tells_them_in_their_Activity_queue_in_their_language_and_not_its_writer()
    {
        await _mona.DescribeAsync(_task, $"Ask [@x](hasana:person/{_huda.Id}) and [@me](hasana:person/{_mona.Id})");

        InboxItemView english = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ARABIC, Ct);
        InboxItemView arabic = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));

        Assert.Equal(($"{Isolated("Mona Al-Saud")} mentioned you in the description of {Isolated("Sketch the hero")}", NoticeKind.MentionedYou, _task), (english.Text, english.Kind, english.TaskId));
        Assert.Equal($"تمت الإشارة إليك في وصف المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", arabic.Text);
        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task Saving_a_description_again_tells_only_those_its_new_mentions_name()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        string description = $"[@x](hasana:person/{_huda.Id}) [Art](hasana:team/{_art})";
        await _mona.DescribeAsync(_task, description);

        await _mona.DescribeAsync(_task, description);
        await _mona.DescribeAsync(_task, $"Before [@Huda](hasana:person/{_huda.Id}), then [Art team](hasana:team/{_art}) after");
        await _mona.DescribeAsync(_task, $"{description} [@y](hasana:person/{sara.Id})");

        Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Single(await InboxOf(lead).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Single(await InboxOf(sara).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_description_mentioning_a_team_tells_its_lead_and_Dispatchers_but_not_its_members_or_the_leads_above()
    {
        (long design, TestWorkspace.Member lead, TestWorkspace.Member dispatcher, TestWorkspace.Member member, TestWorkspace.Member above) = await DesignTeamAsync();

        await _mona.DescribeAsync(_task, $"[Design](hasana:team/{design})");

        InboxItemView leadItem = Assert.Single(await InboxOf(lead).GetItemsAsync(InboxQueue.Activity, Ct));
        InboxItemView dispatcherItem = Assert.Single(await InboxOf(dispatcher).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal(($"{Isolated("Mona Al-Saud")} mentioned your team {Isolated("Design")} in the description of {Isolated("Sketch the hero")}", NoticeKind.MentionedYourTeam), (leadItem.Text, leadItem.Kind));
        Assert.Equal($"تمت الإشارة إلى فريقك {Isolated("Design")} في وصف المهمة {Isolated("Sketch the hero")} بواسطة {Isolated("Mona Al-Saud")}", dispatcherItem.Text);
        Assert.Empty(await InboxOf(member).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Empty(await InboxOf(above).GetItemsAsync(InboxQueue.Activity, Ct));
    }

    [Fact]
    public async Task A_description_tells_a_lead_it_names_once_and_neither_its_writer_nor_a_deactivated_person()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        TestWorkspace.Member gone = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Dispatcher));
        await _workspace.Admin.Teams.SetMemberAsync(new Application.Teams.MembershipForm { TeamId = _art, PersonId = _mona.Id, Role = TeamRole.Dispatcher }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        await _mona.DescribeAsync(_task, $"[Art](hasana:team/{_art}) [@x](hasana:person/{lead.Id})");

        Assert.Equal(NoticeKind.MentionedYou, Assert.Single(await InboxOf(lead).GetItemsAsync(InboxQueue.Activity, Ct)).Kind);
        Assert.Empty(await InboxOf(_mona).GetItemsAsync(InboxQueue.Activity, Ct));
        await using HasanaDbContext saved = _workspace.OpenDatabase();
        Assert.Equal([lead.Id], await saved.InboxItems.Where(item => item.TaskId == _task).Select(item => item.RecipientId).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_mention_in_a_subtasks_description_tells_the_person_about_the_subtask()
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Ink the hero" }, Ct);

        await _mona.DescribeAsync(subtask, $"[@x](hasana:person/{_huda.Id})");

        InboxItemView item = Assert.Single(await _hudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((subtask, $"{Isolated("Mona Al-Saud")} mentioned you in the description of {Isolated("Ink the hero")}"), (item.TaskId, item.Text));
    }

    [Fact]
    public async Task Items_are_listed_newest_first()
    {
        long second = await _mona.QuickAddAsync((await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId, "Colour the hero");
        await _mona.AssignAsync(_task, _huda.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await _mona.AssignAsync(second, _huda.Id);

        IReadOnlyList<InboxItemView> items = await _hudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct);

        Assert.Equal([second, _task], items.Select(item => item.TaskId));
        Assert.Equal(HasanaServer.START.AddMinutes(5), items[0].At);
    }

    [Fact]
    public async Task Every_notice_is_produced_once_and_handed_to_every_channel_with_its_recipients_and_their_languages()
    {
        RecordingNoticeChannel channel = new();
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Notices(channel));
        long team = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (team, TeamRole.Member));
        TestWorkspace.Member huda = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Member));
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        await workspace.Server.Api<IPersonLanguageService>(huda.Browser).SaveAsync(Language.ARABIC, Ct);
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", team), "Sketch the hero");

        await mona.AssignAsync(task, huda.Id);
        await workspace.Server.Api<ICommentService>(mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"[@x](hasana:person/{huda.Id}) [Art](hasana:team/{team})" }, Ct);

        Assert.Equal(
            [(NoticeKind.Assigned, new[] { "Huda Karim:ar" }), (NoticeKind.MentionedYou, new[] { "Huda Karim:ar" }), (NoticeKind.MentionedYourTeam, new[] { "Lina Haddad:en" })],
            channel.Delivered.Select(delivery => (delivery.Notice.Kind, delivery.Recipients)));
        Assert.All(channel.Delivered, delivery => Assert.Equal((mona.Id, task), (delivery.Notice.ActorId, delivery.Notice.TaskId)));
        Assert.Equal(1, (await workspace.Server.Api<IInboxService>(lina.Browser).GetQueuesAsync(Ct)).Single(queue => queue.Queue == InboxQueue.Activity).NewCount);
    }

    /// <summary>A Design team under Studio with Lina leading it, Dana its Dispatcher, who reads Arabic, and Sara in it, and Omar leading Studio above it.</summary>
    private async Task<(long Design, TestWorkspace.Member Lead, TestWorkspace.Member Dispatcher, TestWorkspace.Member Member, TestWorkspace.Member Above)> DesignTeamAsync()
    {
        long studio = await _workspace.CreateTeamAsync("Studio");
        long design = await _workspace.CreateTeamAsync("Design", studio);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (design, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Dana Omar", (design, TeamRole.Dispatcher));
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Sara Nasser", (design, TeamRole.Member));
        TestWorkspace.Member above = await _workspace.AddPersonToAsync("Omar Haddad", (studio, TeamRole.Lead));
        await _workspace.Server.Api<IPersonLanguageService>(dispatcher.Browser).SaveAsync(Language.ARABIC, Ct);
        return (design, lead, dispatcher, member, above);
    }

    private IInboxService InboxOf(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<long> CommentAsync(string body) => _monaComments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = body }, Ct);

    private static IReadOnlyList<(InboxQueue Queue, int NewCount)> Counts(IReadOnlyList<InboxQueueSummary> queues) =>
        queues.Select(queue => (queue.Queue, queue.NewCount)).ToList();

    private static string Isolated(string name) => $"{ISOLATE_START}{name}{ISOLATE_END}";

    /// <summary>A page whose calls accept <paramref name="acceptLanguage" />, however it is written.</summary>
    private sealed class AcceptingHandler(string acceptLanguage) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
            return base.SendAsync(request, cancellationToken);
        }
    }
}
