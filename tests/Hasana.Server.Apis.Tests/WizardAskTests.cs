using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Asking people to answer a Wizard round: whose move it is, who is told, and when the round is closed.</summary>
public sealed class WizardAskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string ROUND = """{ "config": { "title": "Checkout" }, "questions": [{ "id": "hero", "section": "Look", "title": "Hero", "options": ["Blue", "Red"] }, { "id": "size", "section": "Look", "title": "Size", "options": ["S", "L"] }] }""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    /// <summary>Leads the team, adds the round and owns the task.</summary>
    private TestWorkspace.Member _mona = null!;

    private TestWorkspace.Member _sara = null!;

    /// <summary>Is in no team, so reads the private project's task only as a Follower.</summary>
    private TestWorkspace.Member _omar = null!;

    private long _project;
    private long _task;
    private long _round;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        _round = await UploadAsync("checkout.json");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_round_somebody_is_asked_to_answer_makes_the_card_on_the_Board_their_move_until_they_finish()
    {
        await AskAsync(_mona, _sara);
        Assert.Equal((true, false), (await IsMoveOnBoardAsync(_sara), await IsMoveOnBoardAsync(_mona)));

        await FinishAsync(_sara);
        Assert.False(await IsMoveOnBoardAsync(_sara));

        async Task<bool> IsMoveOnBoardAsync(TestWorkspace.Member reader) =>
            (await reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Layout = ViewLayout.Board }, Ct)).Sections.SelectMany(section => section.Tasks).Single().IsYourMove;
    }

    [Fact]
    public async Task Someone_named_who_could_not_read_the_task_follows_it_and_it_is_their_move_until_they_finish()
    {
        await AskAsync(_mona, _omar);

        InboxItemView item = Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe));
        Assert.Equal((NoticeKind.WizardRoundAsked, _task, "Checkout", false), (item.Kind, item.TaskId, item.Asked, item.Standing.IsSettled));
        Assert.Contains("Sketch the hero", item.Text, StringComparison.Ordinal);
        Assert.Contains((await _omar.Tasks.GetTaskAsync(_task, Ct)).Followers, follower => follower.Id == _omar.Id);
        MyTaskRow row = Assert.Single((await MyTasksAsync(_omar)).YourMove);
        Assert.Equal((_task, new OwedOfKind(OwedKind.WizardRound, 1, null)), (row.Task.Id, Assert.Single(row.Owed)));
        TodayAnswer today = Assert.Single((await MyWork(_omar).GetTodayAsync(Ct)).Answers);
        Assert.Equal((_task, OwedKind.WizardRound, false), (today.OnTask.TaskId, today.OnTask.Owed.Kind, today.IsLate));
        Assert.Equal([_task], await WaitingForAsync(_mona, _omar));

        await FinishAsync(_omar);

        Assert.True(Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe)).Standing.IsSettled);
        Assert.False(await IsTheirMoveAsync(_omar));
        Assert.Empty((await MyWork(_omar).GetTodayAsync(Ct)).Answers);
        Assert.Empty(await WaitingForAsync(_mona, _omar));
        Assert.Equal(WorkStatus.ToDo, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Status);
    }

    [Fact]
    public async Task A_round_lands_on_top_of_what_the_person_must_act_on_beside_what_they_were_assigned_before_and_after()
    {
        long before = await _mona.QuickAddAsync(_project, "Before");
        await _mona.AssignAsync(before, _sara.Id);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await AskAsync(_mona, _sara);

        Assert.Equal([_task, before], (await MyTasksAsync(_sara)).YourMove.Select(row => row.Task.Id));
    }

    [Fact]
    public async Task Whoever_named_the_person_is_told_of_each_finished_set_and_whoever_added_the_round_when_nobody_did()
    {
        await AskAsync(_sara, _omar);
        await FinishAsync(_omar);

        InboxItemView told = Assert.Single(await ItemsAsync(_sara, InboxQueue.WaitingOnOthers));
        Assert.Equal((NoticeKind.WizardRoundFinished, _omar.Id, "Checkout"), (told.Kind, told.Actor.Id, told.Asked));
        Assert.Empty(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers));

        await Rounds(_omar).AnswerAsync(WizardAnswerForm.Of(_round, new WizardReply("size") { Choice = "L" }), Ct);
        await Rounds(_omar).FinishAsync(_round, Ct);
        Assert.Equal(2, await _workspace.ToldAsync(_sara, NoticeKind.WizardRoundFinished));

        await FinishAsync(_sara);
        Assert.Equal(_sara.Id, Assert.Single(await ItemsAsync(_mona, InboxQueue.WaitingOnOthers)).Actor.Id);
    }

    [Fact]
    public async Task Naming_again_changes_nothing_and_someone_taken_away_owes_nothing_and_keeps_what_they_finished()
    {
        await AskAsync(_mona, _omar, _sara);
        await AskAsync(_sara, _omar);
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.WizardRoundAsked));
        await FinishAsync(_sara);

        await Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = _round, RemovedPersonIds = [_omar.Id, _sara.Id] }, Ct);

        Assert.False(await IsTheirMoveAsync(_omar));
        Assert.True(Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe)).Standing.IsSettled);
        WizardProgress left = Assert.Single((await RoundAsync(_mona)).People);
        Assert.Equal((_sara.Id, false, true), (left.Person.Id, left.IsAsked, left.FinishedAt is not null));
    }

    [Fact]
    public async Task Someone_who_finished_before_being_named_is_not_waited_for_and_not_told()
    {
        await FinishAsync(_sara);

        await AskAsync(_mona, _sara);

        Assert.Equal(0, await _workspace.ToldAsync(_sara, NoticeKind.WizardRoundAsked));
        Assert.False(await IsTheirMoveAsync(_sara));
        Assert.True((await RoundAsync(_mona)).IsFinished);
    }

    [Fact]
    public async Task Taking_off_the_finished_answers_asks_their_author_again_and_restoring_them_ends_it()
    {
        await AskAsync(_mona, _omar);
        long file = await FinishAsync(_omar);

        await Files(_workspace.Admin).RemoveAsync(file, Ct);

        InboxItemView again = Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe));
        Assert.Equal((_workspace.Admin.Id, false), (again.Actor.Id, again.Standing.IsSettled));
        Assert.True(await IsTheirMoveAsync(_omar));

        await RestoreAsync(file);
        Assert.False(await IsTheirMoveAsync(_omar));

        await Rounds(_mona).CloseAsync(_round, Ct);
        await Files(_omar).RemoveAsync(file, Ct);
        Assert.False(await IsTheirMoveAsync(_omar));
    }

    [Fact]
    public async Task Someone_who_asks_themselves_again_keeps_the_item_they_were_asked_with()
    {
        await AskAsync(_mona, _omar, _sara);
        await Files(_omar).RemoveAsync(await FinishAsync(_omar), Ct);
        await AssertAskedByAsync(_mona, _omar);

        await Rounds(_sara).CloseAsync(_round, Ct);
        await Rounds(_sara).ReopenAsync(_round, Ct);

        await AssertAskedByAsync(_mona, _sara);
        await AssertAskedByAsync(_sara, _omar);
    }

    [Fact]
    public async Task A_round_closed_by_hand_asks_nobody_and_takes_no_answers_until_it_is_reopened()
    {
        await AskAsync(_mona, _omar, _sara);
        await FinishAsync(_sara);
        await Rounds(_omar).AnswerAsync(WizardAnswerForm.Of(_round, new WizardReply("hero") { Choice = "Red" }), Ct);

        await Rounds(_sara).CloseAsync(_round, Ct);
        await Rounds(_sara).CloseAsync(_round, Ct);

        Assert.False(await IsTheirMoveAsync(_omar));
        WizardRoundSummary closed = await RoundAsync(_omar);
        Assert.Equal((true, false, 2), (closed.IsClosed, closed.CanChange, closed.People.Count));
        Assert.True((await Rounds(_omar).GetFileAsync(_round, Ct)).IsClosed);
        await AssertTakesNothingAsync(_omar);
        await TestWorkspace.AssertRefusedAsync(Refusal.WizardRoundClosed, () => AskAsync(_mona, _mona));
        Assert.NotNull(closed.People.Single(person => person.Person.Id == _sara.Id).FileId);

        await Rounds(_sara).ReopenAsync(_round, Ct);
        await Rounds(_sara).ReopenAsync(_round, Ct);

        Assert.True(await IsTheirMoveAsync(_omar));
        Assert.Equal(_sara.Id, Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe)).Actor.Id);
        Assert.False(await IsTheirMoveAsync(_sara));
        Assert.Equal(1, (await Rounds(_omar).GetFileAsync(_round, Ct)).Mine!.Answered);
    }

    [Theory]
    [InlineData(WorkStatus.Done)]
    [InlineData(WorkStatus.Rejected)]
    public async Task Closing_the_task_closes_its_rounds_and_reopening_it_reopens_those_nobody_closed(WorkStatus status)
    {
        long other = await UploadAsync("second.json");
        await AskAsync(_mona, _omar);
        await Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = other, PersonIds = [_sara.Id] }, Ct);
        await Rounds(_mona).CloseAsync(other, Ct);

        await _workspace.SetStatusDirectlyAsync(_task, status);

        Assert.All(await Rounds(_mona).GetRoundsAsync(_task, Ct), round => Assert.Equal((true, false), (round.IsClosed, round.CanChange)));
        Assert.False(await IsTheirMoveAsync(_omar));
        await AssertTakesNothingAsync(_omar);
        await TestWorkspace.AssertRefusedAsync(Refusal.WizardRoundClosed, () => Rounds(_mona).ReopenAsync(other, Ct));

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.InProgress }, Ct);

        Assert.Equal([(_round, false), (other, true)], (await Rounds(_mona).GetRoundsAsync(_task, Ct)).Select(round => (round.AttachmentId, round.IsClosed)));
        Assert.True(await IsTheirMoveAsync(_omar));
        Assert.False(await IsTheirMoveAsync(_sara));
    }

    [Fact]
    public async Task A_waited_for_round_never_keeps_the_task_from_being_completed()
    {
        await AskAsync(_mona, _omar);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.Equal(WorkStatus.Done, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Status);
    }

    [Fact]
    public async Task Taking_the_rounds_file_off_asks_nobody_and_restoring_it_asks_again()
    {
        await AskAsync(_mona, _omar);
        await Files(_mona).RemoveAsync(_round, Ct);
        Assert.False(await IsTheirMoveAsync(_omar));
        InboxItemView item = Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe));
        Assert.Equal((false, true), (item.IsNew, item.Standing.IsSettled));

        await RestoreAsync(_round);

        Assert.True(await IsTheirMoveAsync(_omar));
        Assert.False(Assert.Single(await ItemsAsync(_omar, InboxQueue.ReviewsForMe)).Standing.IsSettled);
    }

    [Fact]
    public async Task Someone_who_may_no_longer_read_the_task_or_is_deactivated_is_not_waited_for_and_keeps_their_answers()
    {
        await AskAsync(_mona, _omar, _sara);
        await _omar.Followers.UnfollowTaskAsync(_task, Ct);
        Assert.False(await IsTheirMoveAsync(_omar));
        Assert.Equal([_sara.Id], (await RoundAsync(_mona)).People.Select(person => person.Person.Id));
        await FinishAsync(_sara);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_sara.Id, Ct);

        WizardProgress left = Assert.Single((await RoundAsync(_mona)).People);
        Assert.Equal((_sara.Id, false), (left.Person.Id, left.IsAsked));
        Assert.NotNull(left.FileId);
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => AskAsync(_mona, _sara));

        await AskAsync(_mona, _omar);
        Assert.True(await IsTheirMoveAsync(_omar));
    }

    [Fact]
    public async Task Only_whoever_may_change_the_task_changes_the_round()
    {
        await AskAsync(_mona, _omar);
        Assert.False((await RoundAsync(_omar)).CanChange);
        Assert.True((await RoundAsync(_sara)).CanChange);

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AskAsync(_omar, _sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Rounds(_omar).CloseAsync(_round, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Rounds(_omar).ReopenAsync(_round, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = _round, PersonIds = [TestWorkspace.UNKNOWN_ID] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyPeopleAsked, () => Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = _round, PersonIds = [.. Enumerable.Range(1, WizardAskForm.MAX_PEOPLE + 1).Select(id => (long)id)] }, Ct));
        long picture = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWizardRound, () => Rounds(_mona).CloseAsync(picture, Ct));
    }

    [Fact]
    public async Task The_Activity_history_says_who_added_asked_finished_closed_and_reopened_and_not_who_answered()
    {
        await AskAsync(_mona, _omar, _sara);
        await FinishAsync(_omar);
        await Rounds(_mona).ChangeAskedAsync(new WizardAskForm { AttachmentId = _round, RemovedPersonIds = [_sara.Id] }, Ct);
        await Rounds(_mona).CloseAsync(_round, Ct);
        await Rounds(_mona).ReopenAsync(_round, Ct);

        IReadOnlyList<ActivityView> entries = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

        Assert.Equal(
            [ActivityKind.WizardRoundAdded, ActivityKind.WizardRoundAsked, ActivityKind.WizardRoundAsked, ActivityKind.WizardRoundFinished, ActivityKind.WizardRoundAskWithdrawn, ActivityKind.WizardRoundClosed, ActivityKind.WizardRoundReopened],
            entries.OrderBy(entry => entry.Id).Select(entry => entry.Kind).SkipWhile(kind => kind != ActivityKind.WizardRoundAdded));
        Assert.All(entries.Where(entry => entry.Kind.ToString().StartsWith("Wizard", StringComparison.Ordinal)), entry => Assert.Equal("Checkout", entry.To ?? entry.From));
    }

    [Fact]
    public async Task Asking_finishing_and_closing_reach_the_task_and_the_My_Tasks_of_whoever_is_asked()
    {
        await AssertReachesAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), () => AskAsync(_mona, _sara));
        await AssertReachesAsync(new LiveItem(LiveItemKind.Task, _task), () => Rounds(_mona).CloseAsync(_round, Ct));
        await AssertReachesAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), () => Rounds(_mona).ReopenAsync(_round, Ct));
        await AssertReachesAsync(new LiveItem(LiveItemKind.MyWork, _sara.Id), () => FinishAsync(_sara));
    }

    [Fact]
    public async Task People_named_at_once_by_two_members_are_all_asked_once()
    {
        await Task.WhenAll(AskAsync(_mona, _omar), AskAsync(_sara, _omar, _mona), AskAsync(_mona, _sara));

        Assert.Equal([_mona.Id, _omar.Id, _sara.Id], (await RoundAsync(_mona)).People.Select(person => person.Person.Id));
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.WizardRoundAsked));
    }

    private async Task AssertReachesAsync(LiveItem item, Func<Task> change)
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_sara.Browser).WatchAsync(item, signal.SignalAsync);
        await change();
        await signal.WaitAsync();
    }

    private async Task AssertAskedByAsync(TestWorkspace.Member asker, TestWorkspace.Member asked)
    {
        InboxItemView item = Assert.Single(await ItemsAsync(asked, InboxQueue.ReviewsForMe));
        Assert.Equal((asker.Id, false), (item.Actor.Id, item.Standing.IsSettled));
        Assert.True(await IsTheirMoveAsync(asked));
    }

    private async Task AssertTakesNothingAsync(TestWorkspace.Member member)
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.WizardRoundClosed, () => Rounds(member).AnswerAsync(WizardAnswerForm.Of(_round, new WizardReply("hero") { Choice = "Blue" }), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WizardRoundClosed, () => Rounds(member).FinishAsync(_round, Ct));
    }

    private IWizardRoundService Rounds(TestWorkspace.Member member) => _workspace.Server.Api<IWizardRoundService>(member.Browser);

    private IMyWorkService MyWork(TestWorkspace.Member member) => _workspace.Server.Api<IMyWorkService>(member.Browser);

    private IAttachmentService Files(TestWorkspace.Member member) => new AttachmentCalls(_workspace, member).Service;

    private Task<long> UploadAsync(string name) =>
        new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(Encoding.UTF8.GetBytes(ROUND))));

    private Task AskAsync(TestWorkspace.Member asker, params TestWorkspace.Member[] named) =>
        Rounds(asker).ChangeAskedAsync(new WizardAskForm { AttachmentId = _round, PersonIds = [.. named.Select(member => member.Id)] }, Ct);

    private async Task<long> FinishAsync(TestWorkspace.Member member)
    {
        await Rounds(member).AnswerAsync(WizardAnswerForm.Of(_round, new WizardReply("hero") { Choice = "Blue" }), Ct);
        return await Rounds(member).FinishAsync(_round, Ct);
    }

    private Task RestoreAsync(long attachment) =>
        _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachment }, Ct);

    private async Task<WizardRoundSummary> RoundAsync(TestWorkspace.Member member) => (await Rounds(member).GetRoundsAsync(_task, Ct)).Single(round => round.AttachmentId == _round);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, InboxQueue queue) => _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct);

    private Task<MyTasks> MyTasksAsync(TestWorkspace.Member member) => MyWork(member).GetMyTasksAsync(new MyTasksQuery(), Ct);

    private async Task<bool> IsTheirMoveAsync(TestWorkspace.Member member) => (await MyTasksAsync(member)).YourMove.Any(row => row.Task.Id == _task);

    /// <summary>The tasks <paramref name="reader" /> finds by the condition that <paramref name="awaited" /> must act.</summary>
    private async Task<long[]> WaitingForAsync(TestWorkspace.Member reader, TestWorkspace.Member awaited)
    {
        FilterGroup filter = new() { Conditions = [new FilterCondition { Field = FilterField.WhoMustAct, Operator = FilterOperator.Is, Values = [awaited.Id.ToString()] }] };
        return (await _workspace.Server.Api<ISearchService>(reader.Browser).SearchAsync(new SearchForm { Where = filter }, Ct)).Tasks.Items.Select(task => task.Id).ToArray();
    }
}
