using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A review asking whether a task's output is good to use, answered in numbered rounds by the same reviewers; a task has at most one.</summary>
[Index(nameof(TaskId), IsUnique = true)]
public sealed class WorkReview : ITaskScoped
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person who asked for the current round.</summary>
    public long AuthorId { get; set; }

    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves the Author named, for <see cref="ApprovalRule.AtLeast" />.</summary>
    public int? ApprovalsAsked { get; set; }

    /// <summary>Counts the changes to the review, so that two made at once never overwrite each other.</summary>
    [ConcurrencyCheck]
    public int Version { get; set; }

    public List<ReviewReviewer> Reviewers { get; set; } = new();

    /// <summary>The rounds, the first one first.</summary>
    public List<ReviewRound> Rounds { get; set; } = new();

    public TaskItem Task { get; set; } = null!;

    public Person Author { get; set; } = null!;

    public ReviewRound CurrentRound => Rounds.MaxBy(round => round.Number) ?? throw new InvalidOperationException("A review has a round once submitted.");

    public int ApprovalsNeeded => VerdictRule.ApprovalsNeeded(new ApprovalTerms(Rule, Reviewers.Count, ApprovalsAsked));

    /// <summary>How many reviewers approved in the current round.</summary>
    public int Approvals => CurrentRound.Verdicts.Count(verdict => verdict.Kind == Verdict.Approve);

    /// <summary>What the current round's verdicts decide.</summary>
    public ReviewOutcome Outcome => VerdictRule.Decide(CurrentRound.Verdicts.Select(verdict => verdict.Kind).ToList(), ApprovalsNeeded);

    /// <summary>The ids of the reviewers who have neither approved, requested changes nor rejected in the current round.</summary>
    public IEnumerable<long> WaitingOn => Reviewers.Select(reviewer => reviewer.PersonId).Where(id => !HasDecided(id));

    /// <summary>Whether another round may be asked for: the current one is decided or over.</summary>
    public bool CanBeResubmitted => CurrentRound.EndedAt is not null || Outcome != ReviewOutcome.Pending;

    /// <summary>Starts the next round at <paramref name="now" /> and answers the status it gives the task.</summary>
    public WorkStatus Submit(DateTimeOffset now)
    {
        Rounds.Add(new ReviewRound { Number = Rounds.Count + 1, SubmittedAt = now });
        Version++;
        return VerdictRule.StatusOf(ReviewOutcome.Pending);
    }

    /// <summary>Why the verdict is not taken, or null when it is.</summary>
    public VerdictDenial? Check(VerdictAttempt attempt)
    {
        if (Reviewers.All(reviewer => reviewer.PersonId != attempt.ReviewerId))
            return VerdictDenial.NotAReviewer;

        if (attempt.Round != CurrentRound.Number || CurrentRound.EndedAt is not null)
            return VerdictDenial.RoundOver;

        return attempt.Verdict != Verdict.Comment && HasDecided(attempt.ReviewerId) ? VerdictDenial.AlreadyAnswered : null;
    }

    /// <summary>Adds a verdict <see cref="Check" /> allows to the current round; the status the task takes, or null when the outcome stays as it was.</summary>
    public WorkStatus? Answer(ReviewVerdict verdict)
    {
        ReviewOutcome before = Outcome;
        CurrentRound.Verdicts.Add(verdict);
        Version++;
        return Outcome == before ? null : VerdictRule.StatusOf(Outcome);
    }

    /// <summary>
    ///     Notes that a person set the task's status by hand: the current round ends at <paramref name="now" />, unless it sent the work
    ///     back and the task stays open, when its other reviewers may still answer.
    /// </summary>
    public void SetByHand(WorkStatus status, DateTimeOffset now)
    {
        bool isSentBack = Outcome is ReviewOutcome.ChangesRequested or ReviewOutcome.Rejected;
        if (CurrentRound.EndedAt is not null || (isSentBack && !status.IsClosed()))
            return;

        CurrentRound.EndedAt = now;
        Version++;
    }

    private bool HasDecided(long personId) => CurrentRound.Verdicts.Any(verdict => verdict.ReviewerId == personId && verdict.Kind != Verdict.Comment);
}
