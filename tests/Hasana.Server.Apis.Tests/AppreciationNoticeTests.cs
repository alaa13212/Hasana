using System.Collections.Concurrent;
using Hasana.Application.Appreciations;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Mona, the assignee of a done task, is told of its Appreciations, and which are left to play for them.</summary>
public sealed class AppreciationNoticeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan MINUTE = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HOUR = TimeSpan.FromHours(1);
    private static readonly TimeSpan DAY = TimeSpan.FromDays(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _task;

    private IInboxService Inbox => InboxOf(_cast.Mona);

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _task = await AddDoneAsync(_cast.Mona.Id);
        await Inbox.MarkQueueSeenAsync(InboxQueue.Activity, Ct);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Theory]
    [InlineData("en", "Dina Saleh appreciated Sketch|Sami Nasser and Dina Saleh appreciated Sketch|Lina Farouk, Sami Nasser and Dina Saleh appreciated Sketch|Omar Haddad, Lina Farouk and 2 others appreciated Sketch")]
    [InlineData("ar", "وصلك شكر على Sketch من Dina Saleh|وصلك شكر على Sketch من Sami Nasser وDina Saleh|وصلك شكر على Sketch من Lina Farouk، Sami Nasser وDina Saleh|وصلك شكر على Sketch من Omar Haddad، Lina Farouk وشخصين آخرين")]
    public async Task One_item_names_up_to_three_givers_or_two_and_a_count_newest_first(string language, string sentences)
    {
        await _cast.Workspace.Server.Api<IPersonLanguageService>(_cast.Mona.Browser).SaveAsync(Language.Find(language)!, Ct);
        List<string> told = new();
        foreach (TestWorkspace.Member giver in new[] { _cast.Dina, _cast.Sami, _cast.Lina, _cast.Omar })
        {
            await GiveAsync(giver);
            InboxItemView item = await SingleAsync();
            Assert.Equal((giver.Id, _task, true), (item.Actor.Id, item.TaskId, item.IsNew));
            told.Add(Plain(item.Text));
        }

        Assert.Equal(sentences.Split('|'), told);
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    public async Task Another_persons_makes_the_item_New_again_at_the_top_and_brings_it_back(string dealt)
    {
        await GiveAsync(_cast.Dina);
        InboxItemView before = await SingleAsync();
        await (dealt == "seen" ? Inbox.MarkSeenAsync(before.Id, Ct) : Inbox.ArchiveAsync(before.Id));

        await GiveAsync(_cast.Sami);

        InboxItemView after = await SingleAsync();
        Assert.Equal((before.Id, true, before.At + MINUTE), (after.Id, after.IsNew, after.At));
        Assert.Empty(await Inbox.GetArchivedAsync(Ct));
    }

    [Fact]
    public async Task Another_persons_leaves_a_snoozed_item_until_its_time_when_it_is_New_and_names_both()
    {
        await GiveAsync(_cast.Dina);
        await Inbox.SnoozeAsync(new InboxRowPick((await SingleAsync()).Id, false), SnoozePeriod.ThreeHours);

        await GiveAsync(_cast.Sami);
        await SeeAsync();

        Assert.Empty(await ToldAsync());
        Assert.Single(await Inbox.GetSnoozedAsync(Ct));
        Assert.False((await ReadAsync()).HasUnseen);
        _cast.Workspace.Server.Clock.Advance(3 * HOUR);
        InboxItemView back = await SingleAsync();
        Assert.True(back.IsNew);
        Assert.Equal("Sami Nasser and Dina Saleh appreciated Sketch", Plain(back.Text));
        Assert.True((await ReadAsync()).HasUnseen);
        Assert.Empty(await SeeAsync());
        Assert.False((await SingleAsync()).IsNew);
    }

    [Fact]
    public async Task One_person_makes_the_item_New_at_most_once_a_day()
    {
        await GiveAsync(_cast.Sami);
        await GiveAsync(_cast.Dina);
        await SeeAsync();

        await Service(_cast.Dina).TakeBackAppreciationAsync(_task, Ct);
        await GiveAsync(_cast.Dina);
        InboxItemView again = await SingleAsync();
        Assert.False(again.IsNew);
        Assert.Equal("Dina Saleh and Sami Nasser appreciated Sketch", Plain(again.Text));

        await Service(_cast.Dina).TakeBackAppreciationAsync(_task, Ct);
        _cast.Workspace.Server.Clock.Advance(DAY);
        await GiveAsync(_cast.Dina);
        Assert.True((await SingleAsync()).IsNew);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_only_giver_who_takes_theirs_back_and_gives_again_brings_an_item_that_is_not_New_and_a_celebration(bool isFirstSeen)
    {
        await GiveAsync(_cast.Dina);
        if (isFirstSeen)
            await SeeAsync();

        await Service(_cast.Dina).TakeBackAppreciationAsync(_task, Ct);
        Assert.Empty(await ToldAsync());
        await GiveAsync(_cast.Dina);

        Assert.False((await SingleAsync()).IsNew);
        Assert.True((await ReadAsync()).HasUnseen);
        Assert.Single(await SeeAsync());
    }

    [Fact]
    public async Task One_of_two_givers_who_takes_theirs_back_before_the_assignee_looks_does_not_make_the_item_New_again_that_day()
    {
        await GiveAsync(_cast.Dina);
        await SeeAsync();
        await GiveAsync(_cast.Sami);
        await Service(_cast.Sami).TakeBackAppreciationAsync(_task, Ct);
        Assert.True((await SingleAsync()).IsNew);
        Assert.Empty(await SeeAsync());

        await GiveAsync(_cast.Sami);

        InboxItemView again = await SingleAsync();
        Assert.False(again.IsNew);
        Assert.Equal("Sami Nasser and Dina Saleh appreciated Sketch", Plain(again.Text));
        Assert.Equal("Sami Nasser", Assert.Single(await SeeAsync()).Name);
    }

    [Fact]
    public async Task Changing_one_leaves_the_item_as_it_is_and_only_what_was_not_seen_is_left_to_play()
    {
        await GiveAsync(_cast.Dina);
        InboxItemView before = await SingleAsync();
        await ChangeAsync(Celebration.Flowers);
        InboxItemView after = await SingleAsync();
        Assert.Equal(before.Tags, after.Tags);
        Assert.Equal(before, after with { Tags = before.Tags });
        Assert.Equal(Celebration.Flowers, Assert.Single(await SeeAsync()).Celebration);

        await ChangeAsync(Celebration.Balloons);

        Assert.False((await SingleAsync()).IsNew);
        Assert.False((await ReadAsync()).HasUnseen);
        Assert.Empty(await SeeAsync());

        Task ChangeAsync(Celebration celebration) => Service(_cast.Dina).ChangeAppreciationAsync(new AppreciationForm { TaskId = _task, Celebration = celebration }, Ct);
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    [InlineData("snoozed")]
    public async Task Taking_one_back_shortens_the_item_and_the_last_removes_it(string dealt)
    {
        await GiveAsync(_cast.Dina);
        await GiveAsync(_cast.Sami);
        long itemId = (await SingleAsync()).Id;
        await (dealt switch
        {
            "seen" => Inbox.MarkSeenAsync(itemId, Ct),
            "archived" => Inbox.ArchiveAsync(itemId),
            _ => Inbox.SnoozeAsync(new InboxRowPick(itemId, false), SnoozePeriod.OneDay),
        });
        InboxItemView before = Assert.Single(await PlaceAsync());

        await Service(_cast.Sami).TakeBackAppreciationAsync(_task, Ct);
        InboxItemView shorter = Assert.Single(await PlaceAsync());
        Assert.Equal("Dina Saleh appreciated Sketch", Plain(shorter.Text));
        Assert.Equal((before.IsNew, before.At, _cast.Dina.Id), (shorter.IsNew, shorter.At, shorter.Actor.Id));

        await Service(_cast.Dina).TakeBackAppreciationAsync(_task, Ct);
        Assert.Empty(await PlaceAsync());

        async Task<IReadOnlyList<InboxItemView>> PlaceAsync() => dealt switch
        {
            "seen" => await ToldAsync(),
            "archived" => await Inbox.GetArchivedAsync(Ct),
            _ => await Inbox.GetSnoozedAsync(Ct),
        };
    }

    [Fact]
    public async Task The_unseen_ones_are_given_out_once_newest_first_and_mark_the_item_seen()
    {
        await GiveAsync(_cast.Dina, Celebration.Trophy);
        await GiveAsync(_cast.Sami, Celebration.Flowers);
        Assert.True((await ReadAsync()).HasUnseen);
        Assert.False((await _cast.Sami.Tasks.GetTaskAsync(_task, Ct)).Appreciations.HasUnseen);
        Assert.Empty(await Service(_cast.Sami).SeeAppreciationsAsync(_task, Ct));

        ConcurrentBag<IReadOnlyList<AppreciationView>> devices = new();
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR UPDATE", async () => devices.Add(await SeeAsync()), async () => devices.Add(await SeeAsync()));

        Assert.Equal([0, 2], devices.Select(played => played.Count).Order());
        Assert.Equal([("Sami Nasser", Celebration.Flowers), ("Dina Saleh", Celebration.Trophy)], devices.Single(played => played.Count > 0).Select(played => (played.Name, played.Celebration)));
        Assert.False((await SingleAsync()).IsNew);
        Assert.False((await ReadAsync()).HasUnseen);

        await GiveAsync(_cast.Lina, Celebration.HighFive);
        Assert.Equal("Lina Farouk", Assert.Single(await SeeAsync()).Name);
    }

    [Fact]
    public async Task Two_given_at_once_make_one_item()
    {
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR UPDATE", () => GiveNowAsync(_cast.Dina), () => GiveNowAsync(_cast.Sami));

        Assert.Contains("Dina Saleh", (await SingleAsync()).Text, StringComparison.Ordinal);
        Assert.Contains("Sami Nasser", (await SingleAsync()).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_is_told_to_the_assignee_the_task_had_when_it_was_given()
    {
        await GiveAsync(_cast.Dina);
        await SetStatusAsync(_task, WorkStatus.ToDo);
        await _cast.Sami.AssignAsync(_task, _cast.Sami.Id);
        await SetStatusAsync(_task, WorkStatus.Done);
        await GiveAsync(_cast.Lina);

        Assert.Equal("Dina Saleh appreciated Sketch", Plain((await SingleAsync()).Text));
        Assert.Equal("Lina Farouk appreciated Sketch", Plain(Assert.Single(await ToldAsync(_cast.Sami)).Text));
        Assert.Equal("Dina Saleh", Assert.Single(await SeeAsync()).Name);
        Assert.Equal("Lina Farouk", Assert.Single(await Service(_cast.Sami).SeeAppreciationsAsync(_task, Ct)).Name);
    }

    [Fact]
    public async Task One_for_a_task_without_an_assignee_tells_nobody()
    {
        long task = await AddDoneAsync(null);

        await Service(_cast.Dina).GiveAppreciationAsync(new AppreciationForm { TaskId = task, Celebration = Celebration.Trophy }, Ct);

        foreach (TestWorkspace.Member member in new[] { _cast.Mona, _cast.Dina, _cast.Sami, _cast.Lina, _cast.Omar })
            Assert.Empty(await ToldAsync(member));
    }

    [Fact]
    public async Task No_Notice_channel_is_handed_one()
    {
        int before = _cast.Workspace.Server.Notices.Delivered.Count;

        await GiveAsync(_cast.Dina);
        await GiveAsync(_cast.Sami);
        await Service(_cast.Sami).TakeBackAppreciationAsync(_task, Ct);

        Assert.Single(await ToldAsync());
        Assert.Equal(before, _cast.Workspace.Server.Notices.Delivered.Count);
    }

    [Fact]
    public async Task Seeing_those_of_a_task_that_is_not_there_is_refused() =>
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Service(_cast.Mona).SeeAppreciationsAsync(_task + 1000, Ct));

    /// <summary><paramref name="text" /> without the marks that keep names apart from the words around them.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private async Task<long> AddDoneAsync(long? assigneeId)
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        if (assigneeId is { } id)
            await _cast.Sami.AssignAsync(task, id);

        await SetStatusAsync(task, WorkStatus.Done);
        return task;
    }

    private Task SetStatusAsync(long taskId, WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    /// <summary>Has <paramref name="giver" /> appreciate the task a minute later.</summary>
    private Task GiveAsync(TestWorkspace.Member giver, Celebration celebration = Celebration.Confetti)
    {
        _cast.Workspace.Server.Clock.Advance(MINUTE);
        return GiveNowAsync(giver, celebration);
    }

    private Task GiveNowAsync(TestWorkspace.Member giver, Celebration celebration = Celebration.Confetti) =>
        Service(giver).GiveAppreciationAsync(new AppreciationForm { TaskId = _task, Celebration = celebration }, Ct);

    private Task<IReadOnlyList<AppreciationView>> SeeAsync() => Service(_cast.Mona).SeeAppreciationsAsync(_task, Ct);

    private async Task<AppreciationsView> ReadAsync() => (await _cast.Mona.Tasks.GetTaskAsync(_task, Ct)).Appreciations;

    private async Task<InboxItemView> SingleAsync() => Assert.Single(await ToldAsync());

    private Task<IReadOnlyList<InboxItemView>> ToldAsync() => ToldAsync(_cast.Mona);

    /// <summary>What Activity tells <paramref name="member" /> of Appreciations.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        (await InboxOf(member).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.Appreciated).ToList();

    private IAppreciationService Service(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IAppreciationService>(member.Browser);

    private IInboxService InboxOf(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IInboxService>(member.Browser);
}
