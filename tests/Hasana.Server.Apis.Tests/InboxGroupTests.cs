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
        await _inbox.ArchiveGroupAsync((await AssignedAsync())[0].Id, Ct);

        IReadOnlyList<InboxItemView> archived = await _inbox.GetArchivedAsync(Ct);
        Assert.Equal([2, 2], archived.Select(item => item.Group!.Count));
        Assert.Empty(await AssignedAsync());
        Assert.Equal(0, await CountAsync(InboxQueue.AssignedToMe));
        long whileAway = await AssignNewAsync();
        await _inbox.RestoreGroupAsync(archived[0].Id, Ct);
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
        await _inbox.SnoozeGroupAsync(new SnoozeInboxItemForm { ItemId = (await AssignedAsync())[0].Id, Period = SnoozePeriod.ThreeHours }, Ct);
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

        await _inbox.ArchiveGroupAsync(shown, Ct);

        Assert.Equal(unshown, Assert.Single(await AssignedAsync()).TaskId);
        Assert.Equal(2, (await _inbox.GetArchivedAsync(Ct)).Count);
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
            await _inbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = alone, Period = SnoozePeriod.OneDay }, Ct);
        else
            await _inbox.ArchiveAsync(alone, Ct);
        Assert.Equal([2, 2], (await AssignedAsync()).Select(item => item.Group!.Count));
        await _inbox.RestoreAsync(alone, Ct);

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

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).ArchiveGroupAsync(shown, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).RestoreGroupAsync(shown, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => InboxOf(_mona).SnoozeGroupAsync(new SnoozeInboxItemForm { ItemId = shown }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSnoozePeriod, () => _inbox.SnoozeGroupAsync(new SnoozeInboxItemForm { ItemId = shown, Period = (SnoozePeriod)42 }, Ct));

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

    /// <summary>Has Mona assign a new task to Huda.</summary>
    private async Task<long> AssignNewAsync()
    {
        long task = await AddAsync();
        await _mona.AssignAsync(task, _huda.Id);
        return task;
    }
}
