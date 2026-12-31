using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>A task's reviews, the Work review and the Decision requests, with whether approval completes the task, and what they come to together.</summary>
public sealed record TaskReviewState(WorkReview? Work, IReadOnlyList<DecisionRequest> DecisionRequests, bool IsCompletedByApproval)
{
    /// <summary>Whether a decider's answer is waited for.</summary>
    public bool IsWaitingForDecision => DecisionRequests.Any(decision => decision.IsWaiting);

    /// <summary>Whether a deliverable or a Decision request cannot go on without a person who cannot answer now, which gives the move to the Author, or to the lead in place of a deactivated one.</summary>
    public bool IsStalled => Stallables.Any(stallable => stallable.IsStalled);

    /// <summary>Whether any deliverable sits with its reviewers, or a decider's answer is waited for, as <see cref="NoteAwaited" /> last noted the former, and nothing is stalled.</summary>
    public bool IsWithReviewers => !IsStalled && ((Work?.Deliverables.Any(deliverable => deliverable.IsAwaited) ?? false) || IsWaitingForDecision);

    /// <summary>Whether an open required Decision request keeps the task from being completed.</summary>
    public bool IsHeldByDecision => DecisionRequests.Any(decision => decision.IsRequired && decision.IsOpen);

    /// <summary>Whether a Work review is standing and not approved, for more than an objection that was set aside.</summary>
    public bool HasOpenWork => Work is { IsStanding: true, IsHeldBack: false, Outcome: not ReviewOutcome.Approved };

    /// <summary>Whether any Decision request is open.</summary>
    public bool HasOpenDecision => DecisionRequests.Any(decision => decision.IsOpen);

    /// <summary>The Expected deliverables of the task, with their kinds.</summary>
    public IReadOnlyList<ExpectedDeliverable> Expected { get; init; } = [];

    /// <summary>The Expected deliverables that are needed and not delivered now; one whose Deliverable was taken off the Work review is among them.</summary>
    public IEnumerable<ExpectedDeliverable> Missing =>
        Expected.Where(item => item.IsMissing || (item is { State: not ExpectedState.NotNeeded, Deliverable: { } deliverable } && Work?.Deliverables.Contains(deliverable) != true));

    /// <summary>Whether the task waits on reviewers or a decider and nothing is back or left with the assignee, which pauses its Due date.</summary>
    public bool IsAwaited => !IsStalled && !Expected.Any(item => item.IsLeftToDeliver) && Work is not { IsBackWithAssignee: true } && (Work is { IsWaiting: true } || IsWaitingForDecision);

    /// <summary>
    ///     The status the reviews give the task: that of a Work review that sent the work back, else Approved once the review approves (unless that approval returned the task along its Request chain),
    ///     no required decision is open and no Expected deliverable is missing, else Awaiting decision while a decider is waited on, else that of the Work review, else In progress.
    /// </summary>
    public WorkStatus Status
    {
        get
        {
            WorkStatus? work = Work?.StatusWhen(IsCompletedByApproval);
            if (work is WorkStatus.ChangesRequested or WorkStatus.ReviewRejected)
                return work.Value;

            bool isApproved = work == WorkStatus.Approved && Work!.IsStanding;
            if (isApproved && !IsHeldByDecision && !Missing.Any())
                return WorkStatus.Approved;

            if (IsWaitingForDecision)
                return WorkStatus.AwaitingDecision;

            return work is null or WorkStatus.Approved ? WorkStatus.InProgress : work.Value;
        }
    }

    /// <summary>The hand-off the task returns along if the Work review is approved now and nothing expected is missing; null when nobody handed it off.</summary>
    public ChainReturn? Return { get; init; }

    /// <summary>Whether the Work review stands approved.</summary>
    public bool IsWorkApproved => Work is { Outcome: ReviewOutcome.Approved, IsStanding: true };

    private IEnumerable<IStallable> Stallables => (Work?.Deliverables ?? []).Concat<IStallable>(DecisionRequests);

    /// <summary>The Expected deliverable that stands as <paramref name="deliverable" />, also one marked Not needed since; null for none.</summary>
    public ExpectedDeliverable? ExpectedAs(Deliverable? deliverable) => deliverable is null ? null : Expected.FirstOrDefault(item => item.Deliverable == deliverable);

    /// <summary>
    ///     The name of the one Review type that all a task in <paramref name="status" /> waits for was asked with, which shows in place of
    ///     In review or Awaiting decision; null otherwise.
    /// </summary>
    public string? PendingTypeName(WorkStatus status)
    {
        List<string> names = status switch
        {
            WorkStatus.InReview when Work is not null => Work.Deliverables.Where(deliverable => deliverable is { IsOptional: false, IsPending: true })
                .Select(deliverable => deliverable.TypeName).Distinct().ToList(),
            WorkStatus.AwaitingDecision => DecisionRequests.Where(decision => decision.IsWaiting).Select(decision => decision.TypeName).Distinct().ToList(),
            _ => [],
        };
        return names is [{ Length: > 0 } name] ? name : null;
    }

    /// <summary>
    ///     Notes on <paramref name="task" />, whose reviews these are, and on every deliverable who is waited for, and keeps the record of who was
    ///     asked as it stands at <paramref name="now" />.
    /// </summary>
    public void NoteAwaitedOn(TaskItem task, DateTimeOffset now)
    {
        NoteOwningAssignee(task.AssigneeId);
        task.PendingTypeName = PendingTypeName(task.Status);
        NoteAwaited();
        task.IsWithReviewers = IsWithReviewers && !task.IsClosed;
        NoteAsks(new AskMoment(task, now));
    }

    /// <summary>Keeps the record of who was asked in every round, as <see cref="NoteAwaited" /> last noted.</summary>
    public void NoteAsks(AskMoment moment)
    {
        foreach (Deliverable deliverable in Work?.Deliverables ?? [])
            deliverable.NoteAsks(moment);

        foreach (DecisionRequest request in DecisionRequests)
            request.NoteAsks(moment);
    }

    /// <summary>Whether the leads have the move on something stalled of the task, which is closed when <paramref name="isTaskClosed" />, in place of a deactivated Author.</summary>
    public bool IsLeftToLeads(bool isTaskClosed) => Stallables.Any(stallable => stallable.IsLeftToLeads(isTaskClosed));

    /// <summary>
    ///     What somebody who cannot answer now stalls on <paramref name="task" />, whose reviews these are, for each who has the move, <paramref name="leadIds" /> in place of a deactivated Author, and was not
    ///     told before; it is noted as told.
    /// </summary>
    public IReadOnlyList<Stall> TakeStalls(TaskItem task, IReadOnlyList<long> leadIds) => Stallables.ToList().SelectMany(stallable => stallable.TakeStalls(task.IsClosed, leadIds)).ToList();

    /// <summary>Forgets who was told of what is no longer stalled.</summary>
    public void ForgetEndedStalls()
    {
        foreach (IStallable stallable in Stallables)
            stallable.ForgetEndedStall();
    }

    /// <summary>Notes on every deliverable whose own work it is, while the person with <paramref name="assigneeId" /> is assigned the task, null for nobody: theirs when it stands for an Expected deliverable.</summary>
    public void NoteOwningAssignee(long? assigneeId)
    {
        foreach (Deliverable deliverable in Work?.Deliverables ?? [])
        {
            bool isExpected = Expected.Any(item => item.Deliverable is { } handed ? handed == deliverable : item.DeliverableId is { } id && id == deliverable.Id);
            deliverable.NoteOwningAssignee(new OwnWork(assigneeId, isExpected).OwningAssigneeId);
        }
    }

    /// <summary>Notes on every deliverable who is waited for.</summary>
    public void NoteAwaited()
    {
        foreach (Deliverable deliverable in Work?.Deliverables ?? [])
            deliverable.NoteAwaited();
    }
}
