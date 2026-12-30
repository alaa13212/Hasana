using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Undoing the completing, reopening or declining of a Selection.</summary>
public sealed class SelectionStatusUndoTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly DUE = new(2026, 12, 22);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private TestWorkspace.Member _sara = null!;
    private long _sketch;
    private long _ink;

    private TestWorkspace.Member Mona => _cast.Mona;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));
        _sara = await _cast.Workspace.AddPersonToAsync("Sara Nasser", (_cast.ArtId, TeamRole.Member));
        _sketch = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch");
        _ink = await _sara.QuickAddOwnAsync(_cast.ProjectId, "Ink");
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task Undo_opens_every_completed_task_again_even_one_that_waited_on_another_and_tells_nobody()
    {
        long paint = await _sara.QuickAddOwnAsync(_cast.ProjectId, "Paint");
        await WaitAsync(_ink, _sketch);
        await WaitAsync(paint, _ink);
        await Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.InProgress }, Ct);
        int entries = await CountEntriesAsync(_sketch, _ink);

        SelectionStatusResult completed = await SetAsync(WorkStatus.Done, _sketch, _ink);

        Assert.Equal((2, 0, false), (completed.ChangedCount, completed.KeptCount, completed.IsEachClosedBefore));
        Assert.Equal([WorkStatus.Done, WorkStatus.Done], await StatusesAsync(_sketch, _ink));
        Assert.Equal(0, await Mona.Undo.UndoEachAsync(completed.UndoTokens, Ct));
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal([WorkStatus.ToDo, WorkStatus.InProgress], await StatusesAsync(_sketch, _ink));
        Assert.Equal(entries, await CountEntriesAsync(_sketch, _ink));
        Assert.Equal(1, (await Mona.Tasks.GetTaskAsync(_ink, Ct)).Dependencies.OpenBlockingCount);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
    }

    [Fact]
    public async Task Undo_completes_reopened_tasks_again()
    {
        await SetAsync(WorkStatus.Done, _sketch, _ink);

        SelectionStatusResult reopened = await SetAsync(WorkStatus.ToDo, _sketch, _ink);

        Assert.Equal((2, true), (reopened.ChangedCount, reopened.IsEachClosedBefore));
        Assert.Equal(0, await Mona.Undo.UndoEachAsync(reopened.UndoTokens, Ct));
        Assert.Equal([WorkStatus.Done, WorkStatus.Done], await StatusesAsync(_sketch, _ink));
    }

    [Fact]
    public async Task Tasks_of_which_one_was_open_do_not_count_as_all_reopened()
    {
        await SetAsync(WorkStatus.Done, _sketch);
        await SetAsync(WorkStatus.InProgress, _ink);

        SelectionStatusResult mixed = await SetAsync(WorkStatus.ToDo, _sketch, _ink);

        Assert.Equal((2, false), (mixed.ChangedCount, mixed.IsEachClosedBefore));
    }

    [Fact]
    public async Task Declined_tasks_put_back_count_as_reopened()
    {
        await DeclineAsync();

        SelectionStatusResult reopened = await SetAsync(WorkStatus.ToDo, _sketch, _ink);

        Assert.Equal((2, true), (reopened.ChangedCount, reopened.IsEachClosedBefore));
    }

    [Fact]
    public async Task Closing_the_offer_tells_whoever_waits_outside_the_Selection_once_and_nobody_of_a_task_completed_with_it()
    {
        long paint = await _sara.QuickAddOwnAsync(_cast.ProjectId, "Paint");
        await WaitAsync(_ink, _sketch);
        await WaitAsync(paint, _sketch);
        await WaitAsync(paint, _ink);

        SelectionStatusResult completed = await SetAsync(WorkStatus.Done, _sketch, _ink);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
        await Mona.Undo.CloseEachAsync(completed.UndoTokens, Ct);
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal(1, await _cast.Workspace.ToldAsync(_sara, NoticeKind.BlockingTaskCompleted));
    }

    [Fact]
    public async Task A_repeating_task_stays_completed_and_open_subtasks_are_counted_once()
    {
        long outline = await SubtaskAsync(_sketch, "Outline");
        await SubtaskAsync(outline, "Thumbnails");
        long selected = await SubtaskAsync(_sketch, "Colours");
        await _sara.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _ink, Due = new DateUpdate(DUE) }, Ct);
        await Mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _ink, Kind = RepeatKind.WorkingDays }, Ct);

        SelectionStatusResult completed = await SetAsync(WorkStatus.Done, _sketch, _ink, selected);

        Assert.Equal((3, 1, 2), (completed.ChangedCount, completed.KeptCount, completed.OpenSubtaskCount));
        Assert.Equal(0, await Mona.Undo.UndoEachAsync(completed.UndoTokens, Ct));
        Assert.Equal([WorkStatus.ToDo, WorkStatus.Done, WorkStatus.ToDo], await StatusesAsync(_sketch, _ink, selected));
    }

    [Fact]
    public async Task A_task_changed_since_is_left_and_counted_while_the_others_are_undone()
    {
        SelectionStatusResult completed = await SetAsync(WorkStatus.Done, _sketch, _ink);
        await _sara.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _ink, Status = WorkStatus.InProgress }, Ct);

        Assert.Equal(2, await _sara.Undo.UndoEachAsync(completed.UndoTokens, Ct));
        Assert.Equal([WorkStatus.Done, WorkStatus.InProgress], await StatusesAsync(_sketch, _ink));

        Assert.Equal(1, await Mona.Undo.UndoEachAsync(completed.UndoTokens, Ct));
        Assert.Equal([WorkStatus.ToDo, WorkStatus.InProgress], await StatusesAsync(_sketch, _ink));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_decline_tells_the_Requester_of_each_task_once_when_the_offer_ends(bool isClosed)
    {
        SelectionStatusResult declined = await DeclineAsync();
        Assert.Equal((2, false), (declined.ChangedCount, declined.IsEachClosedBefore));
        Assert.Equal(0, await _cast.Workspace.ToldAsync(Mona, NoticeKind.Declined));

        if (isClosed)
        {
            await _cast.Lina.Undo.CloseEachAsync(declined.UndoTokens, Ct);
            Assert.Equal(2, await _cast.Workspace.ToldAsync(Mona, NoticeKind.Declined));
        }

        await _cast.Workspace.ExpireDateChangesAsync();
        Assert.Equal(2, await _cast.Workspace.ToldAsync(Mona, NoticeKind.Declined));
    }

    [Fact]
    public async Task Undoing_a_decline_puts_every_task_back_in_the_Intake_and_tells_nobody()
    {
        SelectionStatusResult declined = await DeclineAsync();
        Assert.Equal([WorkStatus.Rejected, WorkStatus.Rejected], await StatusesAsync(_sketch, _ink));

        Assert.Equal(0, await _cast.Lina.Undo.UndoEachAsync(declined.UndoTokens, Ct));
        await _cast.Workspace.ExpireDateChangesAsync();

        Assert.Equal([WorkStatus.ToDo, WorkStatus.ToDo], await StatusesAsync(_sketch, _ink));
        Assert.True((await _cast.Lina.Tasks.GetTaskAsync(_sketch, Ct)).Triage.CanTriage);
        Assert.Equal(0, await _cast.Workspace.ToldAsync(Mona, NoticeKind.Declined));
    }

    [Fact]
    public async Task More_changes_than_a_Selection_holds_are_refused()
    {
        Guid[] tokens = Enumerable.Range(0, SelectionLimits.MAX_COUNT + 1).Select(_ => Guid.NewGuid()).ToArray();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => Mona.Undo.UndoEachAsync(tokens, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => Mona.Undo.CloseEachAsync(tokens, Ct));
    }

    private Task<SelectionStatusResult> SetAsync(WorkStatus status, params long[] taskIds) =>
        Of(Mona).SetStatusAsync(new SelectionStatusForm { TaskIds = [.. taskIds], Status = status, IsNoticeHeld = true }, Ct);

    /// <summary>Has Mona ask Engineering for both tasks, and Lina decline them.</summary>
    private async Task<SelectionStatusResult> DeclineAsync()
    {
        _sketch = await Mona.QuickAddAsync(_cast.ProjectId, "Rig");
        _ink = await Mona.QuickAddAsync(_cast.ProjectId, "Skin");
        foreach (long taskId in new[] { _sketch, _ink })
            await Mona.AssignTeamAsync(taskId, _cast.EngineeringId);

        return await Of(_cast.Lina).DeclineAsync(new SelectionDeclineForm { TaskIds = [_sketch, _ink], Reason = "Not this season", IsNoticeHeld = true }, Ct);
    }

    private Task<long> SubtaskAsync(long parentId, string name) => Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private Task WaitAsync(long blockedId, long blockingId) =>
        _cast.Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blockedId, OtherTaskId = blockingId, Direction = DependencyDirection.BlockedBy }, Ct);

    private async Task<int> CountEntriesAsync(params long[] taskIds)
    {
        int count = 0;
        foreach (long taskId in taskIds)
            count += (await _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(taskId, Ct)).Count;

        return count;
    }

    private async Task<IReadOnlyList<WorkStatus>> StatusesAsync(params long[] taskIds)
    {
        List<WorkStatus> statuses = [];
        foreach (long taskId in taskIds)
            statuses.Add((await Mona.Tasks.GetTaskAsync(taskId, Ct)).Status);

        return statuses;
    }

    private ISelectionService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ISelectionService>(member.Browser);
}
