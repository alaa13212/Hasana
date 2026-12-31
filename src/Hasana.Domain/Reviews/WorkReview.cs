using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A review asking whether a task's output is good to use, in deliverables that are each reviewed on their own; a task has at most one.</summary>
[Index(nameof(TaskId), IsUnique = true)]
public sealed class WorkReview : ITaskScoped
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>Counts the changes to the review, so that two made at once never overwrite each other.</summary>
    [ConcurrencyCheck]
    public int Version { get; set; }

    /// <summary>When the task returned along its Request chain on this approval, which then completes nothing; null otherwise.</summary>
    public DateTimeOffset? ReturnedAt { get; set; }

    /// <summary>Whether its last approval waits for missing Expected deliverables before it may return the task along its Request chain.</summary>
    public bool IsReturnHeld { get; private set; }

    /// <summary>The id of the hand-off before the assignee when its approval began to wait, while nobody who approved could return the task along that one; null for none.</summary>
    public long? PassedHandOffId { get; private set; }

    /// <summary>Where the review stands, as of its last change.</summary>
    public ReviewState State { get; private set; }

    /// <summary>Whether an Approve on a current round went stale and does not count, as of its last change.</summary>
    public bool HasStaleApproval { get; private set; }

    /// <summary>Whether a Deliverable somebody objected to was set aside and nobody has approved the review since, which it is not approved without.</summary>
    public bool IsObjectionSetAside { get; private set; }

    /// <summary>How many deliverables that are not optional are approved, as of its last change.</summary>
    public int ApprovedDeliverableCount { get; private set; }

    /// <summary>How many deliverables are not optional, as of its last change.</summary>
    public int NeededDeliverableCount { get; private set; }

    public List<Deliverable> Deliverables { get; set; } = new();

    public TaskItem Task { get; set; } = null!;

    /// <summary>What the deliverables that are not optional come to together, which is pending instead of approved while <see cref="IsHeldBack" />.</summary>
    public ReviewOutcome Outcome => IsHeldBack ? ReviewOutcome.Pending : OutcomeOfDeliverables;

    /// <summary>Whether every deliverable that is not optional is approved, and the review is not only for the objection that was set aside.</summary>
    public bool IsHeldBack => IsObjectionSetAside && OutcomeOfDeliverables == ReviewOutcome.Approved;

    /// <summary>What the deliverables that are not optional come to together: a Reject outranks Request changes, and all of them must be approved; pending when there are none.</summary>
    private ReviewOutcome OutcomeOfDeliverables
    {
        get
        {
            List<ReviewOutcome> outcomes = Required.Select(deliverable => deliverable.Outcome).ToList();
            if (outcomes.Contains(ReviewOutcome.Rejected))
                return ReviewOutcome.Rejected;

            if (outcomes.Contains(ReviewOutcome.ChangesRequested))
                return ReviewOutcome.ChangesRequested;

            return outcomes.Count > 0 && outcomes.All(outcome => outcome == ReviewOutcome.Approved) ? ReviewOutcome.Approved : ReviewOutcome.Pending;
        }
    }

    /// <summary>Whether a deliverable that is not optional waits on its reviewers.</summary>
    public bool IsWaiting => Required.Any(deliverable => deliverable.IsPending);

    /// <summary>Whether any deliverable waits on its reviewers.</summary>
    public bool IsPending => Deliverables.Any(deliverable => deliverable.IsPending);

    /// <summary>Whether the review is neither decided nor waited on, after its pending rounds were ended or an objection was set aside.</summary>
    public bool IsWithdrawn => Outcome == ReviewOutcome.Pending && !IsWaiting;

    /// <summary>Whether any deliverable is a pull request.</summary>
    public bool HasPullRequest => Deliverables.Any(deliverable => deliverable.PullRequest is not null);

    /// <summary>Whether a deliverable that is not optional has a round nothing ended.</summary>
    public bool IsStanding => Required.Any(deliverable => !deliverable.IsOver);

    /// <summary>Whether a deliverable that is not optional is with the assignee: sent back, stalled, or left without an answer while others wait.</summary>
    public bool IsBackWithAssignee =>
        Required.Any(deliverable => !deliverable.IsOver && deliverable.IsSentBack)
        || (IsWaiting && Required.Any(deliverable => deliverable.IsPending ? deliverable.HasNobodyToAnswer || deliverable.IsStalled : deliverable.Outcome != ReviewOutcome.Approved));

    /// <summary>Whether a deliverable that is not optional was rejected and not approved since.</summary>
    public bool HasOpenRejection => Required.Any(deliverable => deliverable.HasOpenRejection);

    /// <summary>The deliverables that are not optional and are approved.</summary>
    [NotMapped]
    public IReadOnlyList<Deliverable> Approved => Required.Where(deliverable => deliverable.Outcome == ReviewOutcome.Approved).ToList();

    private IEnumerable<Deliverable> Required => Deliverables.Where(deliverable => !deliverable.IsOptional);

    /// <summary>The status the review gives its task, in a project whose approval completes it when <paramref name="isCompletedByApproval" />.</summary>
    public WorkStatus StatusWhen(bool isCompletedByApproval)
    {
        ReviewOutcome outcome = Outcome;
        if (outcome == ReviewOutcome.Approved && (!isCompletedByApproval || ReturnedAt is not null))
            return WorkStatus.InProgress;

        return IsWithdrawn ? WorkStatus.InProgress : VerdictRule.StatusOf(outcome);
    }

    /// <summary>Adds a deliverable, starting its first round.</summary>
    public void Add(Deliverable deliverable, RoundStart start)
    {
        Deliverables.Add(deliverable);
        Submit(deliverable, start);
    }

    /// <summary>Starts the next round of one of the deliverables.</summary>
    public void Submit(Deliverable deliverable, RoundStart start)
    {
        if (!deliverable.IsOptional)
            ReturnedAt = null;

        deliverable.IsLetGo = false;
        deliverable.Rounds.Add(new ReviewRound
        {
            Number = deliverable.Rounds.Count + 1,
            AuthorId = start.AuthorId,
            IsByAgent = start.IsByAgent,
            SubmittedAt = start.At,
            Note = start.Note ?? string.Empty,
            EndedAt = start.IsEnded ? start.At : null,
            ShouldKeepApprovals = start.ShouldKeepApprovals,
            DueDate = start.Due.Date,
            DueWorkingDays = start.Due.WorkingDays,
            DueStartedAt = start.At,
            IsMirrored = start.IsMirrored,
            ShouldRequireMerge = start.ShouldRequireMerge,
            IsStartedByGitHub = start.IsStartedByGitHub,
        });
        if (start.Reading is { } reading)
            deliverable.Mirror(reading);

        NoteApprovalOf(deliverable);
        NoteChange();
    }

    /// <summary>Takes over what GitHub says of a deliverable's pull request, counting a change when anything shown or decided moved.</summary>
    public void Mirror(Deliverable deliverable, PullRequestReading reading)
    {
        ReviewOutcome before = deliverable.Outcome;
        if (!deliverable.Mirror(reading))
            return;

        if (deliverable.Outcome != before)
            NoteApprovalOf(deliverable);

        NoteChange();
    }

    /// <summary>Takes over what GitHub says of a deliverable's pull request and leaves its rounds as they are, counting a change when anything shown moved.</summary>
    public void TakeOverPullRequest(Deliverable deliverable, PullRequestSnapshot snapshot)
    {
        if (deliverable.PullRequest!.TakeOver(snapshot))
            NoteChange();
    }

    /// <summary>Notes that GitHub could not be read for a deliverable's pull request.</summary>
    public void LoseSight(Deliverable deliverable)
    {
        if (deliverable.PullRequest!.IsUnreadable)
            return;

        deliverable.PullRequest.IsUnreadable = true;
        NoteChange();
    }

    /// <summary>Asks <paramref name="terms" /> of one of the deliverables instead.</summary>
    public void Change(Deliverable deliverable, DeliverableTerms terms)
    {
        if (deliverable.TeamId != terms.TeamId)
            deliverable.CurrentRound.ForgetTeamReminders();

        (string, string) before = (deliverable.Name, deliverable.Link);
        deliverable.Apply(terms);
        if ((deliverable.Name, deliverable.Link) != before)
            deliverable.CurrentRound.Revise();

        NoteChange();
    }

    public void Remove(Deliverable deliverable)
    {
        Deliverables.Remove(deliverable);
        NoteChange();
    }

    /// <summary>
    ///     Notes that the review has just been approved while Expected deliverables are missing and <paramref name="chainReturn" /> is the hand-off before the assignee, which returns the task only
    ///     through a later <see cref="Approve" />.
    /// </summary>
    public void HoldReturn(ChainReturn? chainReturn)
    {
        ReturnedAt = null;
        if (IsReturnHeld)
            return;

        IsReturnHeld = true;
        PassedHandOffId = IsApprovedAlong(chainReturn) ? null : chainReturn?.HandOffId;
    }

    /// <summary>Notes that the approval which waits is over when the review is not approved any more for want of one of the deliverables in <paramref name="approvedBefore" />.</summary>
    public void EndHoldWithout(IReadOnlyList<Deliverable> approvedBefore)
    {
        if (Outcome != ReviewOutcome.Approved && approvedBefore.Except(Approved).Any())
            (IsReturnHeld, PassedHandOffId) = (false, null);
    }

    /// <summary>
    ///     Notes that the review has just been approved, or that nothing its approval waited for is missing any more: when someone <paramref name="chainReturn" /> names is among those who approved,
    ///     or the approval waited and that is a later hand-off than the one it passed over, the task returns at <paramref name="now" /> and the Approves given so far count in no later round.
    /// </summary>
    public void Approve(ChainReturn? chainReturn, DateTimeOffset now)
    {
        bool isReturning = IsApprovedAlong(chainReturn) || (IsReturnHeld && chainReturn is not null && !(chainReturn.HandOffId <= PassedHandOffId));
        (IsReturnHeld, PassedHandOffId) = (false, null);
        ReturnedAt = isReturning ? now : null;
        if (ReturnedAt is null)
            return;

        foreach (ReviewVerdict verdict in Deliverables.SelectMany(deliverable => deliverable.Rounds).SelectMany(round => round.Verdicts).Where(verdict => verdict.Kind == Verdict.Approve))
            verdict.IsBeforeReturn = true;

        NoteStanding();
    }

    /// <summary>Adds a verdict <see cref="Deliverable.Check" /> allows to the deliverable's current round.</summary>
    public void Answer(Deliverable deliverable, ReviewVerdict verdict)
    {
        verdict.Round = deliverable.CurrentRound;
        verdict.Revision = verdict.Round.Revision;
        verdict.Round.Verdicts.Add(verdict);
        if (verdict.Kind == Verdict.Approve)
            NoteApprovalOf(deliverable);

        NoteChange();
    }

    /// <summary>Takes back the Approve or objection the person gave on the deliverable's current round, which then waits on them again.</summary>
    public void TakeBack(Deliverable deliverable, long personId)
    {
        deliverable.AnswerOf(personId)!.IsReplaced = true;
        NoteChange();
    }

    /// <summary>Notes that <paramref name="finality" /> leaves the verdicts standing on the current rounds final, and answers the ids of those it did.</summary>
    public long[] Finalise(VerdictFinality finality)
    {
        List<ReviewVerdict> standing = Deliverables.SelectMany(deliverable => deliverable.CurrentRound.Verdicts)
            .Where(verdict => verdict is { IsAnswer: true, Finality: null })
            .ToList();
        foreach (ReviewVerdict verdict in standing)
            verdict.Finality = finality;

        return standing.Select(verdict => verdict.Id).ToArray();
    }

    /// <summary>Lets the verdicts with <paramref name="verdictIds" /> be changed again.</summary>
    public void UndoFinality(IReadOnlyCollection<long> verdictIds)
    {
        foreach (ReviewVerdict verdict in Deliverables.SelectMany(deliverable => deliverable.Rounds).SelectMany(round => round.Verdicts).Where(verdict => verdictIds.Contains(verdict.Id)))
            verdict.Finality = null;
    }

    /// <summary>Opens the current rounds again that a status set by a Rule ended, and answers when each had ended.</summary>
    public IReadOnlyDictionary<Deliverable, DateTimeOffset> OpenEndedByRule()
    {
        Dictionary<Deliverable, DateTimeOffset> ended = Deliverables.Where(deliverable => deliverable.IsOver && deliverable.CurrentRound.IsEndedByRule)
            .ToDictionary(deliverable => deliverable, deliverable => deliverable.CurrentRound.EndedAt!.Value);
        foreach (Deliverable deliverable in ended.Keys)
            SetEndByRule(deliverable, null);

        return ended;
    }

    /// <summary>Notes that a Rule's status ended the current round of <paramref name="deliverable" /> at <paramref name="end" />, or no longer does when null.</summary>
    public void SetEndByRule(Deliverable deliverable, DateTimeOffset? end)
    {
        deliverable.CurrentRound.IsEndedByRule = end is not null;
        SetEnd([deliverable], end);
    }

    /// <summary>Notes that the attachments of the deliverable's current round changed, which makes the Approves given on it stale.</summary>
    public void ChangeAttachments(Deliverable deliverable)
    {
        deliverable.CurrentRound.Revision++;
        NoteChange();
    }

    /// <summary>Notes that a deleted attachment of the deliverable's current round is back, which leaves the Approves given on it standing.</summary>
    public void RestoreAttachment(Deliverable deliverable)
    {
        deliverable.CurrentRound.Revise();
        NoteChange();
    }

    /// <summary>Routes an unrouted team deliverable to <paramref name="targetId" />.</summary>
    public void Route(Deliverable deliverable, long targetId)
    {
        deliverable.Route(targetId);
        NoteChange();
    }

    /// <summary>Removes <paramref name="personId" /> from <paramref name="deliverable" />'s reviewers.</summary>
    public void Decline(Deliverable deliverable, long personId)
    {
        deliverable.Decline(personId);
        NoteChange();
    }

    /// <summary>Replaces a reviewer on <paramref name="deliverable" /> with a teammate.</summary>
    public void Hand(Deliverable deliverable, ReviewHandOff handOff)
    {
        deliverable.Hand(handOff);
        NoteChange();
    }

    /// <summary>Ends every pending round at <paramref name="now" />.</summary>
    public void Cancel(DateTimeOffset now) => SetEnd(Deliverables.Where(deliverable => deliverable.IsPending).ToList(), now);

    /// <summary>
    ///     Notes that a person set the task's status by hand: the current rounds end at <paramref name="now" />. While the task stays open,
    ///     a round that sent its deliverable back still hears its reviewers, and so do all of them once the work is sent back.
    /// </summary>
    public void SetByHand(WorkStatus status, DateTimeOffset now)
    {
        bool isOpen = !status.IsClosed();
        bool isSentBack = Required.Any(deliverable => deliverable.IsSentBack);
        SetEnd(Deliverables.Where(deliverable => !deliverable.IsOver && !(isOpen && (isSentBack || deliverable.IsSentBack))).ToList(), now);
    }

    /// <summary>
    ///     Notes that <paramref name="deliverable" /> is no longer needed: unless it is approved, its round ends at <paramref name="now" /> and the review does without it, which
    ///     never approves the review when somebody objected to it.
    /// </summary>
    public void SetAside(Deliverable deliverable, DateTimeOffset now)
    {
        if (deliverable.Outcome == ReviewOutcome.Approved)
            return;

        IsObjectionSetAside |= deliverable is { IsOptional: false, HasOpenObjection: true };
        deliverable.IsOptional = true;
        if (deliverable.IsOver)
            NoteChange();
        else
            SetEnd([deliverable], now);
    }

    /// <summary>
    ///     Notes that <paramref name="deliverable" />, set aside before, is needed again: the review waits for it, a round that sent it back stands open again, and the review is
    ///     no longer held back unless another one that somebody objected to is left aside.
    /// </summary>
    public void TakeUp(Deliverable deliverable)
    {
        deliverable.IsOptional = false;
        IsObjectionSetAside &= Deliverables.Any(other => other is { IsOptional: true, HasOpenObjection: true });
        if (deliverable.IsSentBack)
            SetEnd([deliverable], null);
        else
            NoteChange();
    }

    /// <summary>Opens the ended current rounds of <paramref name="deliverables" /> again as they stood.</summary>
    public void UndoEnd(IReadOnlyList<Deliverable> deliverables) => SetEnd(deliverables, null);

    /// <summary>Whether a task in <paramref name="status" /> was closed by this review: Approved, or Rejected with a rejection still open.</summary>
    public bool IsClosing(WorkStatus status) => status == WorkStatus.Approved || (status == WorkStatus.Rejected && HasOpenRejection);

    /// <summary>What <paramref name="viewer" /> may do on this review.</summary>
    public WorkReviewRights RightsFor(ReviewViewer viewer) => new(
        CheckChange(viewer) is null,
        CheckCancel(viewer) is null);

    /// <summary>Why <paramref name="viewer" /> may not change this review, or null when they may.</summary>
    public ReviewActionDenial? CheckChange(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        Deliverables.Any(deliverable => deliverable.IsReviewer(viewer.PersonId) && !deliverable.IsOwnWorkOf(viewer.PersonId) && (ReturnedAt is null || deliverable.IsPending || deliverable.IsRequiredReviewer(viewer.PersonId)))
            ? ReviewActionDenial.AuthorCannotReview :
        null;

    /// <summary>
    ///     Why <paramref name="viewer" /> may not ask again for one of the deliverables, naming its reviewers anew, or null when they may:
    ///     being its reviewer stops them only while the review has not returned the task.
    /// </summary>
    public ReviewActionDenial? CheckAskAgain(Deliverable deliverable, ReviewViewer viewer)
    {
        ReviewActionDenial? denial = deliverable.CheckResubmit(viewer);
        return denial == ReviewActionDenial.AuthorCannotReview && ReturnedAt is not null ? null : denial;
    }

    /// <summary>Why <paramref name="viewer" /> may not cancel this review, or null when they may.</summary>
    public ReviewActionDenial? CheckCancel(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        !IsPending ? ReviewActionDenial.ReviewRoundOver :
        null;

    /// <summary>Whether someone whose Approve returns the task along <paramref name="chainReturn" /> is among those who approved.</summary>
    private bool IsApprovedAlong(ChainReturn? chainReturn) => chainReturn is not null && Required.Any(deliverable => deliverable.ApprovedBy.Any(chainReturn.Approvers.Contains));

    /// <summary>Notes that <paramref name="deliverable" /> was just answered or submitted, which approves the review when all of it is approved by that.</summary>
    private void NoteApprovalOf(Deliverable deliverable)
    {
        if (deliverable is { IsOptional: false, Outcome: ReviewOutcome.Approved } && OutcomeOfDeliverables == ReviewOutcome.Approved)
            IsObjectionSetAside = false;
    }

    private void NoteChange()
    {
        Version++;
        NoteStanding();
    }

    private void NoteStanding()
    {
        State = Outcome switch
        {
            ReviewOutcome.Approved => ReviewState.Approved,
            ReviewOutcome.ChangesRequested => ReviewState.ChangesRequested,
            ReviewOutcome.Rejected => ReviewState.Rejected,
            _ => IsWaiting ? ReviewState.Waiting : ReviewState.Withdrawn,
        };
        HasStaleApproval = Deliverables.Any(deliverable => deliverable.HasStaleApproval);
        ApprovedDeliverableCount = Approved.Count;
        NeededDeliverableCount = Required.Count();
    }

    private void SetEnd(IReadOnlyList<Deliverable> deliverables, DateTimeOffset? end)
    {
        foreach (Deliverable deliverable in deliverables)
            deliverable.CurrentRound.EndedAt = end;

        if (deliverables.Count > 0)
            NoteChange();
    }
}
