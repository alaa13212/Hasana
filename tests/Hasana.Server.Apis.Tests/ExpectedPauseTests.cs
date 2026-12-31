using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the Due date of a task pauses beside what Lina expects of Mona and Sara approves.</summary>
public sealed class ExpectedPauseTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtReviewersCast _cast = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        (_cast, _task) = await ArtReviewersCast.StartWithTaskAsync(postgres);
        await _cast.Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, Day(10)), Ct);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task The_Due_date_runs_until_nothing_expected_is_left_with_the_assignee()
    {
        long hero = await ExpectAsync("Hero", _cast.Sara.Id);
        long logo = await ExpectAsync("Logo", _cast.Sara.Id);
        await AskAsync(hero);
        Assert.False(await IsPausedAsync());

        await AskAsync(logo);
        Assert.True(await IsPausedAsync());

        await AnswerAsync(hero, Verdict.Approve);
        Assert.True(await IsPausedAsync());

        await AnswerAsync(logo, Verdict.RequestChanges);
        Assert.False(await IsPausedAsync());
    }

    [Fact]
    public async Task The_Due_date_follows_what_is_added_handed_over_taken_back_and_not_needed_while_a_review_waits()
    {
        await AskAsync(await ExpectAsync("Hero", _cast.Sara.Id));
        Assert.True(await IsPausedAsync());

        long notes = await ExpectAsync("Notes");
        Assert.False(await IsPausedAsync());
        Assert.Equal(Day(10), (await DetailAsync()).DueDate);

        await Expected(_cast.Mona).HandOverAsync(new HandOverForm(KeyOf(notes)), Ct);
        Assert.True(await IsPausedAsync());

        await Expected(_cast.Mona).TakeBackAsync(KeyOf(notes), Ct);
        Assert.False(await IsPausedAsync());

        await Expected(_cast.Mona).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(notes), Reason = "Gone" }, Ct);
        Assert.True(await IsPausedAsync());

        await Expected(_cast.Lina).PutBackAsync(KeyOf(notes), Ct);
        Assert.False(await IsPausedAsync());

        await Expected(_cast.Lina).RemoveAsync(KeyOf(notes), Ct);
        Assert.True(await IsPausedAsync());
    }

    [Fact]
    public async Task An_item_added_while_the_Due_date_is_paused_moves_it_out_by_the_days_waited()
    {
        await AskAsync(await ExpectAsync("Hero", _cast.Sara.Id));
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(5));

        await ExpectAsync("Notes");

        Assert.Equal((Day(15), null), ((await DetailAsync()).DueDate, (await DetailAsync()).Pause));
    }

    [Fact]
    public async Task A_verdict_changed_beside_an_item_left_to_deliver_starts_no_pause()
    {
        long hero = await ExpectAsync("Hero", _cast.Sara.Id);
        await AskAsync(hero);
        await AnswerAsync(hero, Verdict.RequestChanges);
        await ExpectAsync("Notes");

        await AnswerAsync(hero, Verdict.Comment);

        Assert.False(await IsPausedAsync());
    }

    /// <summary>The given day of December 2026; the tests start on Tuesday the 8th in a Sunday to Thursday work week.</summary>
    private static DateOnly Day(int day) => new(2026, 12, day);

    private ExpectedDeliverableKey KeyOf(long id) => new(_task, id);

    private Task<TaskDetail> DetailAsync() => _cast.Mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<bool> IsPausedAsync() => (await DetailAsync()).Pause is not null;

    private IExpectedDeliverableService Expected(TestWorkspace.Member member) => _cast.Workspace.Server.Api<IExpectedDeliverableService>(member.Browser);

    private async Task<long> ExpectAsync(string name, long? approverId = null)
    {
        await Expected(_cast.Lina).SaveAsync(new ExpectedDeliverableForm { TaskId = _task, Name = name, Approver = approverId is { } id ? ExpectedApprover.Person(id) : null }, Ct);
        return (await DetailAsync()).Expected.Items[^1].Id;
    }

    private Task AskAsync(long id) =>
        _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ExpectedId = id, ReviewerIds = [_cast.Sara.Id] }] }, Ct);

    /// <summary>Has Sara answer the review of the item with <paramref name="id" />; a comment takes the place of the verdict they gave.</summary>
    private async Task AnswerAsync(long id, Verdict verdict)
    {
        TaskDetail detail = await DetailAsync();
        DeliverableView deliverable = detail.Review!.Deliverables.Single(own => own.Id == detail.Expected.Items.Single(item => item.Id == id).DeliverableId);
        await _cast.Sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable.Id, Round = deliverable.Rounds.Count, Verdict = verdict, IsChange = verdict == Verdict.Comment, Comment = verdict == Verdict.Approve ? string.Empty : "Redo the sky" }, Ct);
    }
}
