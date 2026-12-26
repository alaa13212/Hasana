using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which Inbox items show as one row, how it is worded and counted, and what putting it away does.</summary>
[Collection<OrganisationTests>]
public sealed class InboxGroupTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private IInboxService _inbox = null!;
    private long _art;
    private long _project;
    private int _added;

    public async ValueTask InitializeAsync() => await FillAsync(await TestWorkspace.StartWithAgentToolsAsync(postgres));

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Tasks_one_person_assigned_in_several_changes_of_a_day_are_one_row_worded_in_the_readers_language()
    {
        long first = await AssignNewAsync();
        Assert.Null(Assert.Single(await AssignedAsync()).Group);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(20));
        long second = await AssignNewAsync();

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.ARABIC, Ct);
        IReadOnlyList<InboxItemView> arabic = await AssignedAsync();

        InboxGroupView group = Assert.Single(items.Select(item => item.Group).Distinct())!;
        Assert.Equal((items.Min(item => item.Id), 2, "\u2068Mona Al-Saud\u2069 assigned you 2 tasks"), (group.Id, group.Count, group.Text));
        Assert.Equal([second, first], items.Select(item => item.TaskId));
        Assert.Equal(["Spring release", "Spring release"], items.Select(item => item.TaskProject));
        Assert.Equal("أُسندت إليك مهمتان بواسطة \u2068Mona Al-Saud\u2069", arabic[0].Group!.Text);
        Assert.Equal(1, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task Items_of_two_people_two_kinds_or_two_days_stay_apart()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        await AssignNewAsync();
        await sara.AssignAsync(await sara.QuickAddAsync(_project, "Sara's"), _huda.Id);
        Assert.All(await AssignedAsync(), item => Assert.Null(item.Group));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await AssignNewAsync();

        Assert.All(await AssignedAsync(), item => Assert.Null(item.Group));
        Assert.Equal(3, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task A_day_starts_at_midnight_in_the_organisations_time_zone()
    {
        await FillAsync(await TestWorkspace.StartIsolatedAsync(postgres));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.Organisations.ExecuteUpdateAsync(set => set.SetProperty(organisation => organisation.TimeZone, "Asia/Riyadh"), Ct);
        DateTimeOffset start = HasanaServer.START;
        DateTimeOffset beforeMidnight = new DateTimeOffset(start.Year, start.Month, start.Day, 20, 50, 0, TimeSpan.Zero).AddDays(1);
        _workspace.Server.Clock.Advance(beforeMidnight - _workspace.Server.Clock.GetUtcNow());
        await AssignNewAsync();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(20));
        await AssignNewAsync();
        Assert.All(await AssignedAsync(), item => Assert.Null(item.Group));

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(3));
        long third = await AssignNewAsync();

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal([2, 2, null], items.Select(item => item.Group?.Count));
        Assert.Equal(third, items[0].TaskId);
    }

    [Fact]
    public async Task What_an_agent_did_is_a_group_apart_marked_bot()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

        for (int count = 0; count < 2; count++)
            await agent.CallOkAsync("test_assign", new { taskId = await AddAsync(), personId = _huda.Id });

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal([("\u2068Mona Al-Saud[bot]\u2069 assigned you 2 tasks", 2), ("\u2068Mona Al-Saud\u2069 assigned you 2 tasks", 2)],
            items.Select(item => (item.Group!.Text, item.Group.Count)).Distinct().OrderByDescending(group => group.Text.Contains("[bot]", StringComparison.Ordinal)));
        Assert.Equal(2, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task Tasks_that_reach_two_Intakes_of_one_lead_are_two_groups()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        long build = await _workspace.CreateTeamAsync("Build");
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Lina Haddad", (design, TeamRole.Lead));
        await _workspace.Admin.Teams.SetMemberAsync(new Application.Teams.MembershipForm { TeamId = build, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);
        foreach (long team in new[] { design, build, design, build })
            await _mona.AssignTeamAsync(await AddAsync(), team);

        IReadOnlyList<InboxItemView> items = await InboxOf(lead).GetItemsAsync(InboxQueue.TeamIntake, Ct);

        Assert.Equal(["\u2068Mona Al-Saud\u2069 sent 2 tasks to \u2068Build\u2069's Intake", "\u2068Mona Al-Saud\u2069 sent 2 tasks to \u2068Design\u2069's Intake"],
            items.Select(item => item.Group!.Text).Distinct().Order());
    }

    [Fact]
    public async Task A_task_assigned_twice_that_day_counts_once_and_is_New_again()
    {
        long task = await AssignNewAsync();
        await AssignNewAsync();
        long told = (await AssignedAsync()).Single(item => item.TaskId == task).Id;
        await _inbox.MarkSeenAsync(told, Ct);
        await _mona.AssignAsync(task, _mona.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await _mona.AssignAsync(task, _huda.Id);

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal([2, 2], items.Select(item => item.Group!.Count));
        Assert.Equal((told, task, true), (items[0].Id, items[0].TaskId, items[0].IsNew));
    }

    [Fact]
    public async Task Blocking_tasks_group_and_Mentions_do_not()
    {
        long waiting = await AssignNewAsync();
        long other = await AssignNewAsync();
        long blocker = await AddAsync();
        IDependencyService dependencies = _workspace.Server.Api<IDependencyService>(_mona.Browser);
        foreach (long blocked in new[] { waiting, other })
        {
            await dependencies.SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocker }, Ct);
            await _mona.DescribeAsync(blocked, $"[@x](hasana:person/{_huda.Id})");
        }

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = blocker, Status = WorkStatus.Done }, Ct);

        ILookup<NoticeKind, InboxItemView> activity = (await _inbox.GetItemsAsync(InboxQueue.Activity, Ct)).ToLookup(item => item.Kind);
        Assert.Equal(["\u2068Mona Al-Saud\u2069 made 2 of your tasks wait on tasks that are still open"], activity[NoticeKind.BlockingTaskAdded].Select(item => item.Group!.Text).Distinct());
        Assert.Equal(2, activity[NoticeKind.MentionedYou].Count());
        Assert.All(activity[NoticeKind.MentionedYou], item => Assert.Null(item.Group));
        Assert.Equal(["\u2068Mona Al-Saud\u2069 completed tasks that 2 of your tasks were waiting on"],
            (await _inbox.GetItemsAsync(InboxQueue.WaitingOnOthers, Ct)).Select(item => item.Group!.Text).Distinct());
    }

    [Fact]
    public async Task An_arrival_joins_a_group_while_one_of_its_items_is_New_and_starts_a_row_once_all_are_seen()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        await _inbox.MarkSeenAsync((await AssignedAsync())[0].Id, Ct);
        Assert.Equal(1, await CountAsync(InboxQueue.AssignedToMe));
        await AssignNewAsync();
        Assert.Equal([3, 3, 3], (await AssignedAsync()).Select(item => item.Group!.Count));
        await _inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);

        long fresh = await AssignNewAsync();
        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Null(items.Single(item => item.TaskId == fresh).Group);
        Assert.Equal([3, 3, 3], items.Where(item => item.TaskId != fresh).Select(item => item.Group!.Count));

        await AssignNewAsync();
        Assert.Equal([2, 2, 3, 3, 3], (await AssignedAsync()).Select(item => item.Group!.Count).Order());
        Assert.Equal(1, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task An_arrival_does_not_join_a_group_whose_only_New_item_the_person_no_longer_reads()
    {
        await AssignNewAsync();
        long gone = await AssignNewAsync();
        await _inbox.MarkSeenAsync((await AssignedAsync()).Single(item => item.TaskId != gone).Id, Ct);
        await DeleteAsync(gone);

        await AssignNewAsync();

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal([true, false], items.Select(item => item.IsNew));
        Assert.All(items, item => Assert.Null(item.Group));
    }

    [Fact]
    public async Task A_group_archived_whole_stays_one_row_there_and_when_moved_back_and_takes_no_arrivals()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        await _inbox.ArchiveAsync((await AssignedAsync())[0].Id, isGroup: true);

        IReadOnlyList<InboxItemView> archived = await _inbox.GetArchivedAsync(Ct);
        Assert.Equal([2, 2], archived.Select(item => item.Group!.Count));
        Assert.Empty(await AssignedAsync());
        Assert.Equal(0, await CountAsync(InboxQueue.AssignedToMe));
        long whileAway = await AssignNewAsync();
        await _inbox.RestoreAsync(archived[0].Id, isGroup: true);
        await _inbox.MarkSeenAsync((await AssignedAsync()).Single(item => item.TaskId == whileAway).Id, Ct);
        long later = await AssignNewAsync();

        ILookup<int?, long?> rows = (await AssignedAsync()).ToLookup(item => item.Group?.Count, item => item.TaskId);
        Assert.Equal(archived.Select(item => item.TaskId).Order(), rows[2].Order());
        Assert.Equal([whileAway, later], rows[null].Order());
    }

    [Fact]
    public async Task A_group_snoozed_whole_comes_back_as_one_New_group_that_takes_no_arrivals()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        await _inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        await _inbox.SnoozeAsync(new InboxRowPick((await AssignedAsync())[0].Id, IsGroup: true), SnoozePeriod.ThreeHours);
        Assert.Equal([2, 2], (await _inbox.GetSnoozedAsync(Ct)).Select(item => item.Group!.Count));
        Assert.Empty(await AssignedAsync());

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal([(2, true), (2, true)], (await AssignedAsync()).Select(item => (item.Group!.Count, item.IsNew)));
        Assert.Equal(1, await CountAsync(InboxQueue.AssignedToMe));
        await AssignNewAsync();

        Assert.Equal([null, 2, 2], (await AssignedAsync()).Select(item => item.Group?.Count).Order());
        Assert.Equal(2, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task Putting_the_row_away_leaves_what_arrived_after_it_was_shown()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        long shown = (await AssignedAsync())[0].Id;
        long unshown = await AssignNewAsync();

        await _inbox.ArchiveAsync(shown, isGroup: true);

        Assert.Equal(unshown, Assert.Single(await AssignedAsync()).TaskId);
        Assert.Equal(2, (await _inbox.GetArchivedAsync(Ct)).Count);
    }

    [Fact]
    public async Task A_group_archived_in_two_parts_is_two_rows_that_each_come_back_whole()
    {
        (long[] first, long[] second) = await ArchiveInTwoPartsAsync();

        IReadOnlyList<InboxItemView> archived = await _inbox.GetArchivedAsync(Ct);
        Assert.Equal([2, 2, 3, 3, 3], archived.Select(item => item.Group!.Count));
        await _inbox.RestoreAsync(archived.First(item => item.Group!.Count == 3).Id, isGroup: true);

        Assert.Empty((await AssignedAsync()).Select(item => item.TaskId!.Value).Intersect(second));
        Assert.Equal(2, (await _inbox.GetArchivedAsync(Ct)).Count);
        await _inbox.RestoreAsync((await _inbox.GetArchivedAsync(Ct))[0].Id, isGroup: true);

        Assert.Empty(await _inbox.GetArchivedAsync(Ct));
        ILookup<int, long> rows = (await AssignedAsync()).ToLookup(item => item.Group!.Count, item => item.TaskId!.Value);
        Assert.Equal(first, rows[3].Order());
        Assert.Equal(second, rows[2].Order());
    }

    [Fact]
    public async Task A_group_snoozed_while_newer_items_stay_comes_back_as_a_row_apart_that_is_archived_whole()
    {
        for (int count = 0; count < 3; count++)
            await AssignNewAsync();
        long shown = (await AssignedAsync())[0].Id;
        long[] newer = [await AssignNewAsync(), await AssignNewAsync()];
        await _inbox.SnoozeAsync(new InboxRowPick(shown, IsGroup: true), SnoozePeriod.ThreeHours);
        Assert.Equal([2, 2], (await AssignedAsync()).Select(item => item.Group!.Count));

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(3));
        IReadOnlyList<InboxItemView> back = await AssignedAsync();
        Assert.Equal([2, 2, 3, 3, 3], back.Select(item => item.Group!.Count).Order());
        Assert.Equal(2, await CountAsync(InboxQueue.AssignedToMe));
        long joining = await AssignNewAsync();
        await _inbox.ArchiveAsync(back.First(item => item.Group!.Count == 3).Id, isGroup: true);

        Assert.Equal([3, 3, 3], (await _inbox.GetArchivedAsync(Ct)).Select(item => item.Group!.Count));
        IReadOnlyList<InboxItemView> left = await AssignedAsync();
        Assert.Equal([.. newer, joining], left.Select(item => item.TaskId!.Value).Order());
        Assert.All(left, item => Assert.Equal(3, item.Group!.Count));
    }

    [Fact]
    public async Task Rows_picked_together_are_put_away_together_and_a_group_among_them_stays_one_row()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        long grouped = (await AssignedAsync())[0].Id;
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        long alone = await AssignNewAsync();
        long left = await AssignNewAsync();
        IReadOnlyList<InboxItemView> shown = await AssignedAsync();
        List<InboxRowPick> rows = [new(grouped, IsGroup: true), new(shown.Single(item => item.TaskId == alone).Id, IsGroup: false)];

        await _inbox.SnoozeRowsAsync(new SnoozeInboxRowsForm { Rows = rows, Period = SnoozePeriod.OneDay }, Ct);
        Assert.Equal([null, 2, 2], (await _inbox.GetSnoozedAsync(Ct)).Select(item => item.Group?.Count).Order());
        Assert.Equal(left, Assert.Single(await AssignedAsync()).TaskId);

        await _inbox.RestoreRowsAsync(new InboxRowsForm { Rows = rows }, Ct);
        Assert.Empty(await _inbox.GetSnoozedAsync(Ct));
        Assert.Equal([null, null, 2, 2], (await AssignedAsync()).Select(item => item.Group?.Count).Order());

        await _inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = rows }, Ct);
        Assert.Equal([null, 2, 2], (await _inbox.GetArchivedAsync(Ct)).Select(item => item.Group?.Count).Order());
        Assert.Equal(left, Assert.Single(await AssignedAsync()).TaskId);
    }

    [Fact]
    public async Task Two_parts_of_one_group_picked_together_stay_two_rows()
    {
        await ArchiveInTwoPartsAsync();
        IReadOnlyList<InboxItemView> archived = await _inbox.GetArchivedAsync(Ct);
        List<InboxRowPick> rows = archived.GroupBy(item => item.Group!.Id).Select(group => new InboxRowPick(group.Max(item => item.Id), IsGroup: true)).ToList();

        await _inbox.RestoreRowsAsync(new InboxRowsForm { Rows = rows }, Ct);

        Assert.Empty(await _inbox.GetArchivedAsync(Ct));
        Assert.Equal([2, 2, 3, 3, 3], (await AssignedAsync()).Select(item => item.Group!.Count).Order());
    }

    [Fact]
    public async Task Picking_groups_leaves_others_that_share_the_key_of_one_and_the_number_of_another()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        long[] first = [await AssignNewAsync(), await AssignNewAsync()];
        await _inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct);
        long[] second = [await AssignNewAsync(), await AssignNewAsync()];
        long[] saras = [await _huda.QuickAddAsync(_project, "Lamp"), await _huda.QuickAddAsync(_project, "Chair")];
        foreach (long task in saras)
            await sara.AssignAsync(task, _huda.Id);
        IReadOnlyList<InboxItemView> shown = await AssignedAsync();
        List<InboxRowPick> rows = [.. new[] { second, saras }.Select(tasks => new InboxRowPick(shown.First(item => tasks.Contains(item.TaskId!.Value)).Id, IsGroup: true))];

        await _inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = rows }, Ct);

        Assert.Equal(first, (await AssignedAsync()).Select(item => item.TaskId!.Value).Order());
        Assert.Equal([2, 2, 2, 2], (await _inbox.GetArchivedAsync(Ct)).Select(item => item.Group!.Count));
    }

    [Fact]
    public async Task Rows_of_which_one_is_someone_elses_or_too_many_are_refused_and_nothing_is_put_away()
    {
        await AssignNewAsync();
        long own = Assert.Single(await AssignedAsync()).Id;
        await _huda.AssignAsync(await _huda.QuickAddAsync(_project, "Mona's"), _mona.Id);
        long others = Assert.Single(await InboxOf(_mona).GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => _inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = [new(own, IsGroup: false), new(others, IsGroup: false)] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected,
            () => _inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = [.. Enumerable.Range(0, 101).Select(count => new InboxRowPick(own + count, IsGroup: false))] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSnoozePeriod, () => _inbox.SnoozeRowsAsync(new SnoozeInboxRowsForm { Rows = [new(own, IsGroup: false)], Period = (SnoozePeriod)99 }, Ct));

        Assert.Equal(own, Assert.Single(await AssignedAsync()).Id);
    }

    [Fact]
    public async Task An_item_whose_task_is_deleted_stays_in_its_queue_when_its_row_is_archived()
    {
        await AssignNewAsync();
        long deleted = await AssignNewAsync();
        await AssignNewAsync();
        await DeleteAsync(deleted);

        await _inbox.ArchiveAsync((await AssignedAsync())[0].Id, isGroup: true);
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = deleted }, Ct);

        InboxItemView back = Assert.Single(await AssignedAsync());
        Assert.Equal((deleted, null), (back.TaskId, back.Group));
        Assert.Equal([2, 2], (await _inbox.GetArchivedAsync(Ct)).Select(item => item.Group!.Count));
    }

    [Fact]
    public async Task An_item_of_a_group_told_anew_as_the_row_is_put_away_stays_New_in_its_queue()
    {
        (long renewed, IReadOnlyList<InboxItemView> shown) = await ShowThreeAsync(1);

        Assert.Equal((null, null), await TellAnewDuringAsync(renewed, () => _inbox.ArchiveAsync(shown[0].Id, isGroup: true)));

        InboxItemView left = Assert.Single(await AssignedAsync());
        Assert.Equal((renewed, true), (left.TaskId, left.IsNew));
        Assert.Equal(2, (await _inbox.GetArchivedAsync(Ct)).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rows_are_all_left_when_an_item_one_of_them_names_is_told_anew_meanwhile(bool isGroup)
    {
        (long renewed, IReadOnlyList<InboxItemView> shown) = await ShowThreeAsync(2);
        long named = shown.Single(item => item.TaskId == renewed).Id;
        List<InboxRowPick> rows = isGroup ? [new(named, IsGroup: true)] : [new(named, IsGroup: false), new(shown[^1].Id, IsGroup: false)];

        Assert.Equal((null, Refusal.InboxItemChangedSince), await TellAnewDuringAsync(renewed, () => _inbox.ArchiveRowsAsync(new InboxRowsForm { Rows = rows }, Ct)));

        Assert.Empty(await _inbox.GetArchivedAsync(Ct));
        Assert.Equal(3, (await AssignedAsync()).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_arrival_that_waits_while_the_group_is_seen_or_archived_starts_a_row(bool isArchived)
    {
        await FillAsync(await TestWorkspace.StartIsolatedAsync(postgres));
        await AssignNewAsync();
        await AssignNewAsync();
        long shown = (await AssignedAsync())[0].Id;
        long arriving = await AddAsync();

        await InTurnAsync(() => isArchived ? _inbox.ArchiveAsync(shown, isGroup: true) : _inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct), () => _mona.AssignAsync(arriving, _huda.Id));

        InboxItemView arrived = (await AssignedAsync()).Single(item => item.TaskId == arriving);
        Assert.Equal((null, true), (arrived.Group, arrived.IsNew));
        Assert.Equal(1, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task What_arrives_as_the_queue_is_marked_seen_stays_New()
    {
        await FillAsync(await TestWorkspace.StartIsolatedAsync(postgres));
        await AssignNewAsync();
        await AssignNewAsync();
        long arriving = await AddAsync();

        await InTurnAsync(() => _mona.AssignAsync(arriving, _huda.Id), () => _inbox.MarkQueueSeenAsync(InboxQueue.AssignedToMe, Ct));

        Assert.Equal([arriving], (await AssignedAsync()).Where(item => item.IsNew).Select(item => item.TaskId!.Value));
    }

    [Fact]
    public async Task An_arrival_starts_a_row_for_each_of_two_leads_who_no_longer_read_what_is_New()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        IInboxService[] inboxes =
        [
            InboxOf(await _workspace.AddPersonToAsync("Lina Haddad", (design, TeamRole.Lead))),
            InboxOf(await _workspace.AddPersonToAsync("Omar Saleh", (design, TeamRole.Lead))),
        ];
        long gone = await SendNewAsync(design);
        await SendNewAsync(design);
        foreach (IInboxService inbox in inboxes)
            await inbox.MarkSeenAsync((await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct)).Single(item => item.TaskId != gone).Id, Ct);
        await DeleteAsync(gone);

        await SendNewAsync(design);

        foreach (IInboxService inbox in inboxes)
            Assert.Equal([(null, true), (null, false)], (await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct)).Select(item => (item.Group, item.IsNew)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_item_put_away_leaves_the_group_for_good(bool isSnoozed)
    {
        for (int count = 0; count < 3; count++)
            await AssignNewAsync();
        long alone = (await AssignedAsync())[1].Id;

        if (isSnoozed)
            await _inbox.SnoozeAsync(new InboxRowPick(alone, IsGroup: false), SnoozePeriod.OneDay);
        else
            await _inbox.ArchiveAsync(alone);
        Assert.Equal([2, 2], (await AssignedAsync()).Select(item => item.Group!.Count));
        await _inbox.RestoreAsync(alone);

        IReadOnlyList<InboxItemView> items = await AssignedAsync();
        Assert.Equal([2, null, 2], items.Select(item => item.Group?.Count));
        Assert.Equal(alone, items[1].Id);
        Assert.Equal(2, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task Nobody_puts_away_another_persons_group()
    {
        await AssignNewAsync();
        await AssignNewAsync();
        long shown = (await AssignedAsync())[0].Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).ArchiveAsync(shown, isGroup: true));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).RestoreAsync(shown, isGroup: true));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).SnoozeAsync(new InboxRowPick(shown, IsGroup: true), SnoozePeriod.ThreeHours));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSnoozePeriod, () => _inbox.SnoozeAsync(new InboxRowPick(shown, IsGroup: true), (SnoozePeriod)42));

        Assert.Equal(2, (await AssignedAsync()).Count);
    }

    [Fact]
    public async Task Deleted_tasks_and_those_no_longer_readable_drop_out_until_an_ordinary_row_or_none_is_left()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.AssignAsync(hidden, _huda.Id);
        long deleted = await AssignNewAsync();
        long kept = await AssignNewAsync();
        await _mona.AssignAsync(hidden, _mona.Id);
        await _huda.Followers.UnfollowTaskAsync(hidden, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _huda.Id, Ct);
        Assert.Equal([2, 2], (await AssignedAsync()).Select(item => item.Group!.Count));

        await DeleteAsync(deleted);
        InboxItemView left = Assert.Single(await AssignedAsync());
        Assert.Equal((kept, null, 1), (left.TaskId, left.Group, await CountAsync(InboxQueue.AssignedToMe)));

        await DeleteAsync(kept);
        Assert.Empty(await AssignedAsync());
        Assert.Equal(0, await CountAsync(InboxQueue.AssignedToMe));
    }

    [Fact]
    public async Task Tasks_assigned_at_the_same_moment_share_a_group()
    {
        long first = await AddAsync();
        long second = await AddAsync();

        await Task.WhenAll(_mona.AssignAsync(first, _huda.Id), _mona.AssignAsync(second, _huda.Id));

        Assert.Equal([2, 2], (await AssignedAsync()).Select(item => item.Group!.Count));
    }

    /// <summary>Archives a row of three tasks, on which two more arrived unseen, then those two; the tasks of each part.</summary>
    private async Task<(long[] First, long[] Second)> ArchiveInTwoPartsAsync()
    {
        long[] first = [await AssignNewAsync(), await AssignNewAsync(), await AssignNewAsync()];
        long shown = (await AssignedAsync())[0].Id;
        long[] second = [await AssignNewAsync(), await AssignNewAsync()];
        await _inbox.ArchiveAsync(shown, isGroup: true);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await _inbox.ArchiveAsync((await AssignedAsync())[0].Id, isGroup: true);
        return (first, second);
    }

    /// <summary>Assigns three tasks to Huda and takes back the one at <paramref name="renewed" />; that task and the items as Huda then sees them.</summary>
    private async Task<(long Renewed, IReadOnlyList<InboxItemView> Shown)> ShowThreeAsync(int renewed)
    {
        await FillAsync(await TestWorkspace.StartIsolatedAsync(postgres));
        long[] tasks = [await AssignNewAsync(), await AssignNewAsync(), await AssignNewAsync()];
        await _mona.AssignAsync(tasks[renewed], _mona.Id);
        IReadOnlyList<InboxItemView> shown = await AssignedAsync();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        return (tasks[renewed], shown);
    }

    /// <summary>Has Mona assign <paramref name="task" /> to Huda again while <paramref name="change" /> to Huda's Inbox waits for it.</summary>
    private Task<(Refusal? First, Refusal? Second)> TellAnewDuringAsync(long task, Func<Task> change) => OutcomesInTurnAsync(() => _mona.AssignAsync(task, _huda.Id), change);

    /// <summary>Makes the two changes to Huda's Inbox so that the second waits for the first.</summary>
    private async Task InTurnAsync(Func<Task> first, Func<Task> second) => Assert.Equal((null, null), await OutcomesInTurnAsync(first, second));

    private Task<(Refusal? First, Refusal? Second)> OutcomesInTurnAsync(Func<Task> first, Func<Task> second) =>
        _workspace.Server.InTurnAsync($"SELECT 1 FROM inbox_items WHERE recipient_id = {_huda.Id} ORDER BY id FOR NO KEY UPDATE", (first, second));

    /// <summary>Has Mona and Huda work in Art on <paramref name="workspace" />, with a project of Mona's.</summary>
    private async Task FillAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _inbox = InboxOf(_huda);
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    private IInboxService InboxOf(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private Task<IReadOnlyList<InboxItemView>> AssignedAsync() => _inbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct);

    private async Task<int> CountAsync(InboxQueue queue) => (await _inbox.GetQueuesAsync(Ct)).Single(summary => summary.Queue == queue).NewCount;

    private Task<long> AddAsync() => _mona.QuickAddAsync(_project, $"Task {++_added}");

    private Task DeleteAsync(long taskId) => _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(taskId, Ct);

    /// <summary>Has Mona send a new task to the Intake of the team with <paramref name="teamId" />.</summary>
    private async Task<long> SendNewAsync(long teamId)
    {
        long task = await AddAsync();
        await _mona.AssignTeamAsync(task, teamId);
        return task;
    }

    /// <summary>Has Mona assign a new task to Huda.</summary>
    private async Task<long> AssignNewAsync()
    {
        long task = await AddAsync();
        await _mona.AssignAsync(task, _huda.Id);
        return task;
    }
}
