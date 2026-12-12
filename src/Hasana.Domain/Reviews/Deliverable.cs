using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One part of the work under review, with its own reviewers, approval rule and numbered rounds.</summary>
[Index(nameof(ReviewId))]
public sealed class Deliverable
{
    public const int MAX_NAME_LENGTH = 100;

    public long Id { get; set; }

    public long ReviewId { get; set; }

    /// <summary>What the deliverable is called; empty for the only deliverable of a review that was not named.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Whether the review can be approved without it.</summary>
    public bool IsOptional { get; set; }

    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves the Author named, for <see cref="ApprovalRule.AtLeast" />.</summary>
    public int? ApprovalsAsked { get; set; }

    public List<ReviewReviewer> Reviewers { get; set; } = new();

    /// <summary>The rounds, the first one first.</summary>
    public List<ReviewRound> Rounds { get; set; } = new();

    public WorkReview Review { get; set; } = null!;

    public ReviewRound CurrentRound => Rounds.MaxBy(round => round.Number) ?? throw new InvalidOperationException("A deliverable has a round once submitted.");

    /// <summary>
    ///     How many Approves it takes: what the approval rule asks of the reviewers, and no fewer than those given together with those still
    ///     missing of required reviewers and of reviewers whose objection to an earlier round stands.
    /// </summary>
    public int ApprovalsNeeded => Math.Max(RuleNeeds, Approvals + Reviewers.Count(reviewer => IsNeeded(reviewer) && !HasApproved(reviewer.PersonId)));

    /// <summary>How many of the reviewers' Approves count.</summary>
    public int Approvals => Reviewers.Count(reviewer => HasApproved(reviewer.PersonId));

    /// <summary>What the verdicts decide: the Approves that count, and every objection of the current round, also of those taken off the review.</summary>
    public ReviewOutcome Outcome => VerdictRule.Decide(
        CurrentRound.Verdicts.Select(verdict => verdict.Kind).Where(kind => kind is Verdict.RequestChanges or Verdict.Reject)
            .Concat(Enumerable.Repeat(Verdict.Approve, Approvals)).ToList(),
        ApprovalsNeeded);

    /// <summary>The ids of the reviewers whose Approve or objection the deliverable still waits for.</summary>
    public IEnumerable<long> WaitingOn
    {
        get
        {
            bool isRuleMet = Approvals >= RuleNeeds;
            return Reviewers.Where(reviewer => StandingOf(reviewer.PersonId) is null && (IsNeeded(reviewer) || !isRuleMet)).Select(reviewer => reviewer.PersonId);
        }
    }

    /// <summary>Whether the current round was ended by a cancelled request or a status set by hand.</summary>
    public bool IsOver => CurrentRound.EndedAt is not null;

    /// <summary>Whether the current round still waits for its outcome.</summary>
    public bool IsPending => !IsOver && Outcome == ReviewOutcome.Pending;

    /// <summary>Whether the current round asks for changes or rejects.</summary>
    public bool IsSentBack => Outcome is ReviewOutcome.ChangesRequested or ReviewOutcome.Rejected;

    /// <summary>Whether someone objected, on this round or an earlier one, and the deliverable was not approved since.</summary>
    public bool HasOpenObjection => Outcome != ReviewOutcome.Approved && Rounds.Any(round => round.Verdicts.Any(verdict => verdict.Kind is Verdict.RequestChanges or Verdict.Reject));

    /// <summary>Whether anyone gave a verdict or a comment on any round.</summary>
    public bool HasVerdicts => Rounds.Any(round => round.Verdicts.Count > 0);

    private int RuleNeeds => VerdictRule.ApprovalsNeeded(new ApprovalTerms(Rule, Reviewers.Count, ApprovalsAsked));

    /// <summary>
    ///     The Approve or objection of a person that counts now: theirs in the current round, else an Approve they last gave on an earlier
    ///     round while the current one keeps it.
    /// </summary>
    public Verdict? StandingOf(long personId) => AnswerIn(CurrentRound, personId) ?? (IsFromEarlierRound(personId) ? Verdict.Approve : null);

    /// <summary>Whether the person counts as approving by an Approve given before the current round.</summary>
    public bool IsFromEarlierRound(long personId) => EarlierAnswerOf(personId) == Verdict.Approve;

    /// <summary>Whether the person approved, requested changes or rejected in the current round.</summary>
    public bool HasAnswered(long personId) => AnswerIn(CurrentRound, personId) is not null;

    /// <summary>Why the verdict is not taken, or null when it is.</summary>
    public VerdictDenial? Check(VerdictAttempt attempt)
    {
        if (Reviewers.All(reviewer => reviewer.PersonId != attempt.ReviewerId))
            return VerdictDenial.NotAReviewer;

        if (attempt.Round != CurrentRound.Number || IsOver)
            return VerdictDenial.RoundOver;

        return attempt.Verdict != Verdict.Comment && HasAnswered(attempt.ReviewerId) ? VerdictDenial.AlreadyAnswered : null;
    }

    /// <summary>Takes the name, whether it is optional, the reviewers and approval rule of <paramref name="terms" />.</summary>
    public void Apply(DeliverableTerms terms)
    {
        Name = terms.Name;
        IsOptional = terms.IsOptional;
        Rule = terms.Rule;
        ApprovalsAsked = terms.Rule == ApprovalRule.AtLeast ? terms.ApprovalsAsked : null;
        Reviewers.RemoveAll(reviewer => !terms.ReviewerIds.Contains(reviewer.PersonId));
        Reviewers.AddRange(terms.ReviewerIds.Where(id => Reviewers.All(reviewer => reviewer.PersonId != id)).Select(id => new ReviewReviewer { PersonId = id }).ToList());
        foreach (ReviewReviewer reviewer in Reviewers)
            reviewer.IsRequired = terms.RequiredIds.Contains(reviewer.PersonId);
    }

    private static Verdict? AnswerIn(ReviewRound round, long personId) =>
        round.Verdicts.FirstOrDefault(verdict => verdict.ReviewerId == personId && verdict.Kind != Verdict.Comment)?.Kind;

    /// <summary>Whether the deliverable is not approved without the reviewer: a project rule requires them, or their objection to an earlier round stands.</summary>
    private bool IsNeeded(ReviewReviewer reviewer) => reviewer.IsRequired || EarlierAnswerOf(reviewer.PersonId) is Verdict.RequestChanges or Verdict.Reject;

    /// <summary>The Approve or objection the person last gave on an earlier round; null once they answered the current round or while it keeps no Approves.</summary>
    private Verdict? EarlierAnswerOf(long personId)
    {
        ReviewRound current = CurrentRound;
        if (!current.ShouldKeepApprovals || AnswerIn(current, personId) is not null)
            return null;

        return Rounds.Where(round => round.Number < current.Number).OrderByDescending(round => round.Number)
            .Select(round => AnswerIn(round, personId)).FirstOrDefault(answer => answer is not null);
    }

    private bool HasApproved(long personId) => StandingOf(personId) == Verdict.Approve;
}
