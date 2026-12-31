using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One part of the work under review, with its own reviewers, approval rule and numbered rounds.</summary>
[Index(nameof(ReviewId))]
public sealed class Deliverable : IWorkRecord, ISearchable, IStallable
{
    public const int MAX_NAME_LENGTH = 100;

    /// <summary>How many approvals a pull request asks where GitHub requires none and its Author names no number.</summary>
    public const int DEFAULT_GITHUB_APPROVALS = 1;

    public long Id { get; set; }

    public long ReviewId { get; set; }

    /// <summary>What the deliverable is called; empty for one not named, as the only one of a review may be and one asked without a Review type beside typed ones.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Whether the review can be approved without it.</summary>
    public bool IsOptional { get; set; }

    /// <summary>Whether an Expected deliverable was handed over as it and stands as it no longer.</summary>
    public bool IsLetGo { get; set; }

    public ApprovalRule Rule { get; set; }

    /// <summary>The number of Approves the Author named, for <see cref="ApprovalRule.AtLeast" />.</summary>
    public int? ApprovalsAsked { get; set; }

    /// <summary>The team asked to route this deliverable to a teammate; null when no team waits to route.</summary>
    public long? TeamId { get; set; }

    /// <summary>Whether the deliverable sits with its reviewers, or with the team asked to route it, as <see cref="NoteAwaited" /> last noted.</summary>
    public bool IsAwaited { get; set; }

    /// <summary>The ids of those told that it is stalled, kept while its round is ended or its task closed; empty once it goes on.</summary>
    public long[] StallToldIds { get; set; } = [];

    /// <summary>The id of the person those with <see cref="StallToldIds" /> were told stalls it; null once it goes on.</summary>
    public long? StallToldOfId { get; set; }

    /// <summary>The id of the task's assignee while it stands for an Expected deliverable, which makes it their own work; null otherwise, as <see cref="NoteOwningAssignee" /> last noted.</summary>
    [NotMapped]
    public long? OwningAssigneeId { get; private set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary>The id of the Review type it was asked with, which may since be removed; null for none.</summary>
    public long? TypeId { get; set; }

    /// <summary>The name of that Review type when it was asked; empty for none.</summary>
    [StringLength(ReviewType.MAX_NAME_LENGTH)] public string TypeName { get; set; } = string.Empty;

    /// <summary>The id of the kind it was asked as; null for a plain deliverable.</summary>
    public long? KindId { get; set; }

    /// <summary>The link it carries, for a kind that carries one; empty for none.</summary>
    [StringLength(DeliverableLink.MAX_LENGTH)] public string Link { get; set; } = string.Empty;

    /// <summary>The words for its verdicts.</summary>
    public VerdictNames Verdicts { get; set; } = VerdictNames.Standard;

    public List<ReviewReviewer> Reviewers { get; set; } = new();

    /// <summary>The rounds, the first one first.</summary>
    public List<ReviewRound> Rounds { get; set; } = new();

    public WorkReview Review { get; set; } = null!;

    public Team? Team { get; set; }

    public DeliverableKind? Kind { get; set; }

    /// <summary>The pull request the deliverable is; null for any other work.</summary>
    public PullRequest? PullRequest { get; set; }

    /// <summary>Whether GitHub decides the current round.</summary>
    public bool IsMirrored => Rounds.Count > 0 && CurrentRound.IsMirrored;

    public ReviewRound CurrentRound => Rounds.MaxBy(round => round.Number) ?? throw new InvalidOperationException("A deliverable has a round once submitted.");

    /// <summary>
    ///     How many Approves it takes: what the approval rule asks of the reviewers, and no fewer than those given together with those still
    ///     missing of required reviewers and of reviewers whose objection to an earlier round stands. While GitHub decides, the number its
    ///     Author asked, which counts where GitHub requires no review.
    /// </summary>
    public int ApprovalsNeeded => IsMirrored ? ApprovalsAsked ?? DEFAULT_GITHUB_APPROVALS : Math.Max(RuleNeeds, Approvals + Reviewers.Count(reviewer => IsNeeded(reviewer) && !HasApproved(reviewer.PersonId)));

    /// <summary>How many of the reviewers' Approves count.</summary>
    public int Approvals => Reviewers.Count(reviewer => HasApproved(reviewer.PersonId));

    /// <summary>The ids of the reviewers whose Approve counts.</summary>
    public IEnumerable<long> ApprovedBy => Reviewers.Select(reviewer => reviewer.PersonId).Where(HasApproved);

    /// <summary>
    ///     What the verdicts decide: the Approves that count, and every objection of the current round, also of those taken off the review.
    ///     On a round GitHub decides, what the pull request comes to there.
    /// </summary>
    public ReviewOutcome Outcome
    {
        get
        {
            if (IsMirrored)
                return CurrentRound.MirroredOutcome;

            List<Verdict> verdicts = CurrentRound.Verdicts.Where(verdict => verdict.IsObjection).Select(verdict => verdict.Kind)
                .Concat(Enumerable.Repeat(Verdict.Approve, Approvals)).ToList();
            ReviewOutcome outcome = VerdictRule.Decide(verdicts, ApprovalsNeeded);
            if (outcome == ReviewOutcome.Approved && (TeamId is not null || Reviewers.Count == 0 || (Rule == ApprovalRule.AtLeast && ApprovalsAsked > Reviewers.Count)))
                return ReviewOutcome.Pending;

            return outcome;
        }
    }

    /// <summary>The round that stands approved, which is the current one; null while the deliverable is not approved.</summary>
    public ReviewRound? ApprovedRound => Outcome == ReviewOutcome.Approved ? CurrentRound : null;

    /// <summary>The ids of the reviewers whose Approve or objection the deliverable still waits for, none of them deactivated or the assignee whose own work it is; needs each reviewer's person loaded.</summary>
    public IEnumerable<long> WaitingOn => Unanswered.Where(reviewer => !IsUnable(reviewer)).Select(reviewer => reviewer.PersonId);

    /// <summary>Whether the review waits for it and it cannot be approved without a reviewer who is deactivated or the assignee whose own work it is, until somebody else is asked; needs each reviewer's person loaded.</summary>
    public bool IsStalled
    {
        get
        {
            if (IsOptional || IsMirrored || !IsPending)
                return false;

            List<ReviewReviewer> unable = Unanswered.Where(IsUnable).ToList();
            return unable.Count > 0 && (unable.Any(IsNeeded) || Approvals + WaitingOn.Count() + (TeamId is null ? 0 : 1) < RuleNeeds);
        }
    }

    /// <summary>What the request needs while the assignee whose own work it is stalls it; null otherwise. Needs each reviewer's person loaded.</summary>
    public StalledRequest? StalledByAssignee => IsStalled && Unanswered.Any(reviewer => IsOwnWorkOf(reviewer.PersonId))
        ? new StalledRequest(ApprovalsNeeded, Reviewers.Select(reviewer => reviewer.PersonId).Where(id => HasApproved(id) || HasEarlierObjection(id)).ToList())
        : null;

    /// <summary>Whether the current round was ended by a cancelled request or a status set by hand.</summary>
    public bool IsOver => CurrentRound.EndedAt is not null;

    /// <summary>Whether the review does without it since an Expected deliverable let go of it, while it was not approved.</summary>
    public bool IsSetAside => IsLetGo && IsOptional && Outcome != ReviewOutcome.Approved;

    /// <summary>Whether the current round still waits for its outcome.</summary>
    public bool IsPending => !IsOver && Outcome == ReviewOutcome.Pending;

    /// <summary>Whether the current round asks for changes or rejects.</summary>
    public bool IsSentBack => Outcome is ReviewOutcome.ChangesRequested or ReviewOutcome.Rejected;

    /// <summary>Whether the current round waits while it holds an Approve that went stale and does not count.</summary>
    public bool HasStaleApproval =>
        IsPending && !IsMirrored && Reviewers.Any(reviewer => IsApprovedBeforeChange(reviewer.PersonId) && StandingOf(reviewer.PersonId) != Verdict.Approve);

    /// <summary>Whether someone objected, on this round or an earlier one, and the deliverable was not approved since.</summary>
    public bool HasOpenObjection => Outcome != ReviewOutcome.Approved
                                    && Rounds.Any(round => round.Verdicts.Any(verdict => verdict.IsObjection)
                                                           || round is { IsMirrored: true, MirroredOutcome: ReviewOutcome.ChangesRequested or ReviewOutcome.Rejected });

    /// <summary>Whether someone rejected, on this round or an earlier one, and the deliverable was not approved since.</summary>
    public bool HasOpenRejection => Outcome != ReviewOutcome.Approved
                                    && Rounds.Any(round => round.Verdicts.Any(verdict => verdict is { IsObjection: true, Kind: Verdict.Reject })
                                                           || round is { IsMirrored: true, MirroredOutcome: ReviewOutcome.Rejected });

    /// <summary>Whether it may be optional from now: it already is, or no objection to it is open.</summary>
    public bool CanBecomeOptional => IsOptional || !HasOpenObjection;

    /// <summary>
    ///     Whether nobody is asked to answer: no team and no reviewer who can answer is left, until someone is named, or the pull request
    ///     GitHub decides is a draft; needs each reviewer's person loaded.
    /// </summary>
    public bool HasNobodyToAnswer => IsMirrored ? PullRequest is { IsDraft: true } : TeamId is null && !WaitingOn.Any();

    /// <summary>Whether anyone gave a verdict or a comment on any round, or an approval or change request on GitHub.</summary>
    public bool HasVerdicts => Rounds.Any(round => round.Verdicts.Count > 0 || round.GitHubReviews.Count > 0);

    /// <summary>Whoever is asked while the deliverable is awaited: the reviewers waited for and the unrouted team, or GitHub.</summary>
    private IReadOnlyList<Askee> Askees => IsMirrored
        ? [Askee.GIT_HUB]
        : [.. WaitingOn.Select(Askee.OfPerson), .. TeamId is { } teamId ? [Askee.OfTeam(teamId)] : Array.Empty<Askee>()];

    /// <summary>The reviewers whose Approve or objection is still missing, whether they can answer or not.</summary>
    private IEnumerable<ReviewReviewer> Unanswered
    {
        get
        {
            bool isRuleMet = Approvals >= RuleNeeds;
            return Reviewers.Where(reviewer => StandingOf(reviewer.PersonId) is null && (IsNeeded(reviewer) || !isRuleMet));
        }
    }

    private int RuleNeeds =>
        Rule == ApprovalRule.AtLeast && TeamId is null && ApprovalsAsked is { } asked && asked > Reviewers.Count
            ? asked
            : VerdictRule.ApprovalsNeeded(new ApprovalTerms(Rule, Reviewers.Count + (TeamId is not null ? 1 : 0), ApprovalsAsked));

    IReadOnlyList<Staller> IStallable.Stallers => Unanswered.Where(IsUnable).OrderByDescending(IsNeeded).ThenBy(reviewer => reviewer.PersonId)
        .Select(reviewer => new Staller(reviewer.PersonId, !reviewer.IsDeactivated)).ToList();

    long IStallable.AuthorId => CurrentRound.AuthorId;

    Person? IStallable.Author => CurrentRound.Author;

    /// <summary>Notes whose own work it is: that of the assignee with <paramref name="assigneeId" />, or of none when null.</summary>
    public void NoteOwningAssignee(long? assigneeId) => OwningAssigneeId = assigneeId;

    /// <summary>Notes on the deliverable and each of its reviewers whether an answer is waited for from them.</summary>
    public void NoteAwaited()
    {
        IsAwaited = IsPending && !HasNobodyToAnswer;
        HashSet<long> waiting = IsAwaited ? WaitingOn.ToHashSet() : [];
        foreach (ReviewReviewer reviewer in Reviewers)
            reviewer.IsAwaited = waiting.Contains(reviewer.PersonId);
    }

    /// <summary>Keeps the record of who was asked on each round as the deliverable stands, as <see cref="NoteAwaited" /> last noted.</summary>
    public void NoteAsks(AskMoment moment)
    {
        ReviewRound current = CurrentRound;
        AskEnd takenBack = new(AskEnding.TakenBack, moment.At);
        foreach (ReviewRound round in Rounds.Where(round => round != current))
            round.EndAsks(takenBack);

        current.FollowAsks(new AskStanding(IsAwaited && !moment.Task.IsClosed ? Askees : [], moment, askee => EndOf(askee, moment.At)));
    }

    /// <summary>Whether the current round waits for the person's answer.</summary>
    public bool IsWaitingOn(long personId) => IsPending && WaitingOn.Contains(personId);

    /// <summary>Whether the Review due date passed while the current round waits for someone.</summary>
    public bool IsReviewLate(DateOnly today) => IsPending && !HasNobodyToAnswer && today > CurrentRound.DueDate;

    /// <summary>The reminders of the Review due date not yet sent, which it notes as sent.</summary>
    public IReadOnlyList<Reminder> TakeReminders(WorkingCalendar calendar)
    {
        ReviewRound round = CurrentRound;
        if (!IsPending || HasNobodyToAnswer || ReminderWindow.Of(round.DueDate, calendar) is not { } window)
            return [];

        List<Reminder> reminders = new();
        HashSet<long> waiting = WaitingOn.ToHashSet();
        foreach (ReviewReviewer reviewer in Reviewers.Where(reviewer => waiting.Contains(reviewer.PersonId)))
        {
            if (window.Take(reviewer))
                reminders.Add(new Reminder(window.IsLate ? NoticeKind.ReviewLate : NoticeKind.ReviewDueSoon, reviewer.PersonId, ReviewRound: round));
        }

        if (TeamId is { } teamId && window.Take(round))
            reminders.Add(new Reminder(window.IsLate ? NoticeKind.TeamReviewLate : NoticeKind.TeamReviewDueSoon, TeamId: teamId, ReviewRound: round));

        if (window.TakeForAuthor(round))
            reminders.Add(new Reminder(NoticeKind.ReviewLateForAuthor, round.AuthorId, ReviewRound: round));

        return reminders;
    }

    /// <summary>
    ///     The Approve or objection of a person that counts now: theirs in the current round, else a stale Approve they last gave while the
    ///     current round keeps it.
    /// </summary>
    public Verdict? StandingOf(long personId) => AnswerIn(CurrentRound, personId) ?? (EarlierAnswerOf(personId) == Verdict.Approve ? Verdict.Approve : null);

    /// <summary>Whether the person counts as approving by an Approve given on an earlier round.</summary>
    public bool IsFromEarlierRound(long personId) => EarlierAnswerOf(personId) == Verdict.Approve && LastAnswerIn(CurrentRound, personId) is null;

    /// <summary>Whether the person approved the current round before its attachments last changed, and has not answered since.</summary>
    public bool IsApprovedBeforeChange(long personId) => AnswerIn(CurrentRound, personId) is null && LastAnswerIn(CurrentRound, personId) == Verdict.Approve;

    /// <summary>Whether the last Approve or objection of the person, on any round, came from their agent.</summary>
    public bool IsLastAnswerByAgent(long personId) => LastGivenBy(personId) is { IsByAgent: true };

    /// <summary>Whether the person gave an Approve or objection on the current round that is not stale.</summary>
    public bool HasAnswered(long personId) => AnswerIn(CurrentRound, personId) is not null;

    /// <summary>The Approve or objection the person gave on the current round that is not stale; null for none.</summary>
    public ReviewVerdict? AnswerOf(long personId) => LastGivenIn(CurrentRound, personId) is { } given && IsStanding(CurrentRound, given) ? given : null;

    /// <summary>Why the verdict is not taken, or null when it is.</summary>
    public VerdictDenial? Check(VerdictAttempt attempt)
    {
        if (Reviewers.All(reviewer => reviewer.PersonId != attempt.ReviewerId))
            return VerdictDenial.NotAReviewer;

        if (IsOwnWorkOf(attempt.ReviewerId))
            return VerdictDenial.AssigneeNotApprover;

        if (attempt.Verdict == Verdict.Reject && Verdicts.IsRejectHidden)
            return VerdictDenial.RejectNotOffered;

        if (attempt.IsChange && CheckChange(attempt.ReviewerId, attempt.Round) is { } denial)
            return denial;

        if (attempt.IsChange && AnswerOf(attempt.ReviewerId)!.Kind == attempt.Verdict)
            return VerdictDenial.SameVerdict;

        if (!attempt.IsChange && (attempt.Round != CurrentRound.Number || IsOver))
            return VerdictDenial.RoundOver;

        if (attempt is { IsChange: false, Verdict: not Verdict.Comment } && HasAnswered(attempt.ReviewerId))
            return VerdictDenial.AlreadyAnswered;

        return (attempt.IsByAgent || attempt.Verdict == Verdict.Approve) && attempt.Revision != CurrentRound.Revision ? VerdictDenial.WorkChanged : null;
    }

    /// <summary>Why the verdict <paramref name="personId" /> gave on the round with <paramref name="number" /> may no longer be changed, or null when it may.</summary>
    public VerdictDenial? CheckChange(long personId, int number)
    {
        if (number != CurrentRound.Number)
            return VerdictDenial.ChangedAfterNewRound;

        return AnswerOf(personId) switch
        {
            null => IsOver ? VerdictDenial.RoundOver : VerdictDenial.NothingToChange,
            { Finality: VerdictFinality.StatusSet } => VerdictDenial.ChangedAfterStatusSet,
            { Finality: VerdictFinality.NextCopyMade } => VerdictDenial.ChangedAfterNextCopy,
            { IsBeforeReturn: true } => VerdictDenial.ChangedAfterReturn,
            _ => IsOver && !CurrentRound.IsEndedByRule ? VerdictDenial.RoundOver : null,
        };
    }

    /// <summary>Why the deliverable may not change its link to <paramref name="link" />; null when it may.</summary>
    public KindDenial? CheckLink(string link) => Kind is null ? DeliverableKind.CheckPlain(new CarriedValue(link, string.Empty)) : Kind.CheckLink(link);

    /// <summary>Takes the name, whether it is optional, the reviewers, approval rule and unrouted team of <paramref name="terms" />.</summary>
    public void Apply(DeliverableTerms terms)
    {
        Name = terms.Name;
        IsOptional = terms.IsOptional;
        Rule = terms.Rule;
        ApprovalsAsked = terms.Rule == ApprovalRule.AtLeast ? terms.ApprovalsAsked : null;
        TeamId = terms.TeamId;
        Link = terms.Link ?? Link;
        Reviewers.RemoveAll(reviewer => !terms.ReviewerIds.Contains(reviewer.PersonId));
        Reviewers.AddRange(terms.ReviewerIds.Where(id => Reviewers.All(reviewer => reviewer.PersonId != id)).Select(id => new ReviewReviewer { PersonId = id }).ToList());
        foreach (ReviewReviewer reviewer in Reviewers)
            reviewer.IsRequired = terms.RequiredIds.Contains(reviewer.PersonId);
    }

    /// <summary>Whether <paramref name="personId" /> is one of this deliverable's reviewers.</summary>
    public bool IsReviewer(long personId) => Reviewers.Any(reviewer => reviewer.PersonId == personId);

    /// <summary>Whether <paramref name="personId" /> is a reviewer a project rule requires here.</summary>
    public bool IsRequiredReviewer(long personId) => Reviewers.Any(reviewer => reviewer.PersonId == personId && reviewer.IsRequired);

    /// <summary>Whether it stands for an Expected deliverable of a task assigned to the person with <paramref name="personId" />.</summary>
    public bool IsOwnWorkOf(long personId) => OwningAssigneeId == personId;

    /// <summary>Whether the assignee with <paramref name="personId" /> stays one of its reviewers though it is their own work: it is approved, or their Approve counts.</summary>
    public bool KeepsReviewer(long personId) => IsOwnWorkOf(personId) && IsReviewer(personId) && (Outcome == ReviewOutcome.Approved || HasApproved(personId));

    /// <summary>What <paramref name="viewer" /> may do on this deliverable.</summary>
    public DeliverableRights RightsFor(ReviewViewer viewer)
    {
        bool isAsked = IsReviewer(viewer.PersonId) && !IsOver && !HasAnswered(viewer.PersonId);
        bool isJudge = !viewer.IsBarredFromReview && !IsOwnWorkOf(viewer.PersonId);
        bool isRequired = Reviewers.FirstOrDefault(reviewer => reviewer.PersonId == viewer.PersonId)?.IsRequired ?? false;
        return new DeliverableRights(
            isAsked && isJudge,
            CheckResubmit(viewer) is null,
            CheckAttach(viewer, CurrentRound.Number) is null,
            isAsked && !isRequired && !IsOwnWorkOf(viewer.PersonId),
            isAsked,
            TeamId is not null && !IsOver && viewer.CanRoute,
            IsReviewer(viewer.PersonId) && isJudge && CheckChange(viewer.PersonId, CurrentRound.Number) is null);
    }

    /// <summary>Why <paramref name="personId" /> may not decline to review, or null when they may.</summary>
    public VerdictDenial? CheckDecline(long personId)
    {
        if (Reviewers.SingleOrDefault(reviewer => reviewer.PersonId == personId) is not { } seat)
            return VerdictDenial.NotAReviewer;

        if (IsOver)
            return VerdictDenial.RoundOver;

        if (HasAnswered(personId))
            return VerdictDenial.AlreadyAnswered;

        if (IsOwnWorkOf(personId))
            return VerdictDenial.AssigneeNotApprover;

        return seat.IsRequired ? VerdictDenial.RequiredReviewerCannotDecline : null;
    }

    /// <summary>Removes <paramref name="personId" /> from this deliverable's reviewers.</summary>
    public void Decline(long personId) => Reviewers.RemoveAll(reviewer => reviewer.PersonId == personId);

    /// <summary>Why <paramref name="personId" /> may not hand this review to <paramref name="targetId" />, or null when they may.</summary>
    public VerdictDenial? CheckHand(long personId, long targetId)
    {
        if (!IsReviewer(personId))
            return VerdictDenial.NotAReviewer;

        if (IsOver)
            return VerdictDenial.RoundOver;

        if (HasAnswered(personId))
            return VerdictDenial.AlreadyAnswered;

        if (targetId == CurrentRound.AuthorId)
            return VerdictDenial.AuthorCannotReview;

        if (IsOwnWorkOf(targetId))
            return VerdictDenial.AssigneeNotApprover;

        return IsReviewer(targetId) ? VerdictDenial.AlreadyReviewer : null;
    }

    /// <summary>Replaces who hands the review on with who takes it, who keeps any routed team and stands in for every Required reviewer the other answered for, among them the other.</summary>
    public void Hand(ReviewHandOff handOff)
    {
        ReviewReviewer current = Reviewers.Single(reviewer => reviewer.PersonId == handOff.FromPersonId);
        Reviewers.Remove(current);
        IEnumerable<long> own = current.IsRequired && handOff.RequiredIds.Contains(current.PersonId) ? [current.PersonId] : [];
        List<long> answeredFor = current.StandsInForIds.Union(own).Where(id => id != handOff.ToPersonId).ToList();
        Reviewers.Add(new ReviewReviewer { PersonId = handOff.ToPersonId, IsRequired = current.IsRequired, StandsInForIds = answeredFor, TeamId = current.TeamId });
    }

    /// <summary>Why <paramref name="viewer" /> may not route this team review to <paramref name="targetId" />, or null when they may.</summary>
    public ReviewActionDenial? CheckRoute(ReviewViewer viewer, long targetId) =>
        TeamId is null ? ReviewActionDenial.NotTeamRouted :
        IsOver ? ReviewActionDenial.ReviewRoundOver :
        !viewer.CanRoute ? ReviewActionDenial.RouteNotAllowed :
        targetId == CurrentRound.AuthorId ? ReviewActionDenial.AuthorCannotReview :
        IsOwnWorkOf(targetId) ? ReviewActionDenial.AssigneeNotApprover :
        IsReviewer(targetId) ? ReviewActionDenial.AlreadyReviewer :
        null;

    /// <summary>Routes the unrouted team review to <paramref name="targetId" /> and returns the team id.</summary>
    public long Route(long targetId)
    {
        long teamId = TeamId!.Value;
        TeamId = null;
        Reviewers.Add(new ReviewReviewer { PersonId = targetId, TeamId = teamId });
        return teamId;
    }

    /// <summary>Why <paramref name="viewer" /> may not submit a new round of this deliverable, or null when they may.</summary>
    public ReviewActionDenial? CheckResubmit(ReviewViewer viewer) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        IsPending || (IsMirrored && !IsOver && !IsSentBack) ? ReviewActionDenial.ReviewStillPending :
        viewer.IsTaskClosed && !viewer.IsClosedByReview ? ReviewActionDenial.ClosedTaskNotReviewed :
        IsReviewer(viewer.PersonId) ? ReviewActionDenial.AuthorCannotReview :
        null;

    /// <summary>Why <paramref name="viewer" /> may not change attachments on round <paramref name="round" />, or null when they may.</summary>
    public ReviewActionDenial? CheckAttach(ReviewViewer viewer, int? round) =>
        !viewer.CanChange ? ReviewActionDenial.ProjectChangeNotAllowed :
        viewer.IsTaskClosed ? ReviewActionDenial.ClosedTaskNotReviewed :
        IsReviewer(viewer.PersonId) ? ReviewActionDenial.AuthorCannotReview :
        IsOver || round != CurrentRound.Number ? ReviewActionDenial.ReviewRoundOver :
        null;

    /// <summary>
    ///     Whether what GitHub says calls for the next round: a closed pull request is open again, or, since the current round was sent
    ///     back, review is requested again from someone who asked for changes.
    /// </summary>
    public bool CallsForNewRound(PullRequestSnapshot snapshot) =>
        IsMirrored && !IsOver
        && ((CurrentRound.MirroredOutcome == ReviewOutcome.Rejected && snapshot.State == PullRequestState.Open)
            || (CurrentRound.MirroredOutcome == ReviewOutcome.ChangesRequested && snapshot.State == PullRequestState.Open
                && snapshot.Reviews.Any(review => review.Kind == Verdict.RequestChanges && IsAskedAgain(review, snapshot))));

    /// <summary>
    ///     Takes over what GitHub says of the pull request, and decides the current round by it while GitHub decides it and it is not
    ///     over; whether anything shown or decided changed.
    /// </summary>
    public bool Mirror(PullRequestReading reading)
    {
        PullRequestSnapshot snapshot = reading.Snapshot;
        PullRequest pull = PullRequest!;
        ReviewRound round = CurrentRound;
        bool isMadeReady = pull.IsDraft && !snapshot.IsDraft;
        (bool, ReviewOutcome) before = (pull.IsAwaitingMerge, round.MirroredOutcome);
        bool hasNews = pull.TakeOver(snapshot);
        if (!round.IsMirrored || IsOver)
            return hasNews;

        if (isMadeReady)
            round.StartDueOver(reading.Calendar);

        HashSet<string> earlier = Rounds.Where(other => other.Number < round.Number).SelectMany(other => other.GitHubReviews).Select(review => review.NodeId).ToHashSet();
        HashSet<string> recorded = earlier.Concat(round.GitHubReviews.Select(review => review.NodeId)).ToHashSet();
        List<SnapshotReview> seen = snapshot.Reviews.Where(review => !recorded.Contains(review.NodeId)).ToList();
        round.GitHubReviews.AddRange(seen.Select(review => new GitHubReview { NodeId = review.NodeId, Login = review.Login, Kind = review.Kind, At = review.At }));
        round.Mirror(DecisionOf(reading, earlier));
        return hasNews || seen.Count > 0 || (pull.IsAwaitingMerge, round.MirroredOutcome) != before;
    }

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);

    /// <summary>
    ///     Whether the one who gave <paramref name="review" /> is asked for another: it was given during the current round, or they were
    ///     not asked at the last read.
    /// </summary>
    private bool IsAskedAgain(SnapshotReview review, PullRequestSnapshot snapshot) =>
        snapshot.RequestedNames.Contains(review.Login, StringComparer.OrdinalIgnoreCase)
        && (CurrentRound.GitHubReviews.Any(recorded => recorded.NodeId == review.NodeId) || !PullRequest!.RequestedNames.Contains(review.Login, StringComparer.OrdinalIgnoreCase));

    /// <summary>The last Approve or objection the person gave on the round, stale or not.</summary>
    private static ReviewVerdict? LastGivenIn(ReviewRound round, long personId) =>
        round.Verdicts.Where(verdict => verdict.ReviewerId == personId && verdict.IsAnswer).MaxBy(verdict => verdict.Revision);

    /// <summary>The last Approve or objection the person gave on any round, stale or not.</summary>
    private ReviewVerdict? LastGivenBy(long personId) =>
        Rounds.OrderByDescending(round => round.Number).Select(round => LastGivenIn(round, personId)).FirstOrDefault(given => given is not null);

    private static Verdict? LastAnswerIn(ReviewRound round, long personId) => LastGivenIn(round, personId)?.Kind;

    /// <summary>The person's Approve or objection on the round that is not stale: any objection, or an Approve given since its attachments last changed.</summary>
    private static Verdict? AnswerIn(ReviewRound round, long personId) =>
        LastGivenIn(round, personId) is { } verdict && IsStanding(round, verdict) ? verdict.Kind : null;

    /// <summary>Whether <paramref name="verdict" />, the last its reviewer gave on the round, is not stale.</summary>
    private static bool IsStanding(ReviewRound round, ReviewVerdict verdict) => verdict.Kind != Verdict.Approve || verdict.Revision == round.Revision;

    /// <summary>Whether the deliverable is not approved without the reviewer: a project rule requires them, or their objection to an earlier round stands.</summary>
    private bool IsNeeded(ReviewReviewer reviewer) => reviewer.IsRequired || HasEarlierObjection(reviewer.PersonId);

    /// <summary>Whether the person's objection to an earlier round stands.</summary>
    private bool HasEarlierObjection(long personId) => EarlierAnswerOf(personId) is Verdict.RequestChanges or Verdict.Reject;

    /// <summary>
    ///     The Approve or objection the person last gave, on an earlier round or as a stale Approve of the current one; null once they
    ///     answered the current round, while it keeps no Approves, or when the last is an Approve of an earlier round the task returned on or one
    ///     given before a verdict on the current round they took back.
    /// </summary>
    private Verdict? EarlierAnswerOf(long personId)
    {
        ReviewRound current = CurrentRound;
        if (!current.ShouldKeepApprovals || AnswerIn(current, personId) is not null)
            return null;

        ReviewVerdict? last = LastGivenBy(personId);
        bool isOfCurrent = last is not null && current.Verdicts.Contains(last);
        bool isTakenBackSince = last is { Kind: Verdict.Approve } && current.ReplacedOf(personId).Any(verdict => !isOfCurrent || verdict.Id > last.Id);
        return isTakenBackSince || (last is { IsBeforeReturn: true } && !isOfCurrent) ? null : last?.Kind;
    }

    /// <summary>How the ask of <paramref name="askee" />, who is not waited for at <paramref name="now" />, ended on the current round.</summary>
    private AskEnd EndOf(Askee askee, DateTimeOffset now)
    {
        if (CurrentRound.EndedAt is { } cancelledAt)
            return new AskEnd(AskEnding.Cancelled, cancelledAt);

        if (askee == Askee.GIT_HUB)
            return new AskEnd(IsMirrored && Outcome != ReviewOutcome.Pending ? AskEnding.Answered : AskEnding.TakenBack, now);

        if (askee.PersonId is { } personId && HasAnswered(personId))
            return new AskEnd(AskEnding.Answered, LastGivenIn(CurrentRound, personId)!.At);

        bool isStillAsked = askee.PersonId is { } reviewerId ? IsReviewer(reviewerId) : askee.TeamId == TeamId;
        return new AskEnd(isStillAsked ? AskEnding.Settled : AskEnding.TakenBack, now);
    }

    /// <summary>Whether <paramref name="reviewer" /> cannot answer now: deactivated, or the assignee whose own work it is.</summary>
    private bool IsUnable(ReviewReviewer reviewer) => reviewer.IsDeactivated || IsOwnWorkOf(reviewer.PersonId);

    private bool HasApproved(long personId) => StandingOf(personId) == Verdict.Approve;

    /// <summary>
    ///     What the pull request comes to: merged is approved, closed unmerged is rejected, an open one follows GitHub's decision or,
    ///     without one, the approvals the deliverable asks. A change request answered by a later round sends nothing back again.
    ///     The first objection sends back and the last approval approves, or the read does where GitHub shows neither.
    /// </summary>
    private MirroredDecision DecisionOf(PullRequestReading reading, IReadOnlySet<string> earlier)
    {
        PullRequestSnapshot snapshot = reading.Snapshot;
        PullRequest pull = PullRequest!;
        pull.IsAwaitingMerge = false;
        if (snapshot.State != PullRequestState.Open)
        {
            bool isMerged = snapshot.State == PullRequestState.Merged;
            return new MirroredDecision(isMerged ? ReviewOutcome.Approved : ReviewOutcome.Rejected, snapshot.ClosedAt ?? snapshot.AskedAt, isMerged);
        }

        List<SnapshotReview> counted = snapshot.Reviews.Where(review => snapshot.Decision is not null || reading.ShouldCountBots || !review.IsBot).ToList();
        List<SnapshotReview> objections = counted.Where(review => review.Kind == Verdict.RequestChanges).ToList();
        List<SnapshotReview> approvals = counted.Where(review => review.Kind == Verdict.Approve).ToList();
        List<SnapshotReview> unanswered = objections.Where(review => !earlier.Contains(review.NodeId)).ToList();
        bool isSentBack = snapshot.Decision switch
        {
            ReviewDecision.ChangesRequested => objections.Count == 0 || unanswered.Count > 0,
            null => unanswered.Count > 0,
            _ => false,
        };
        if (isSentBack)
            return new MirroredDecision(ReviewOutcome.ChangesRequested, unanswered.MinBy(review => review.At)?.At ?? snapshot.AskedAt);

        bool isApproved = snapshot.Decision == ReviewDecision.Approved
                          || (snapshot.Decision is null && objections.Count == 0 && approvals.Count >= ApprovalsNeeded);
        if (!isApproved || pull.IsDraft)
            return MirroredDecision.PENDING;

        pull.IsAwaitingMerge = CurrentRound.ShouldRequireMerge;
        return CurrentRound.ShouldRequireMerge ? MirroredDecision.PENDING : new MirroredDecision(ReviewOutcome.Approved, approvals.MaxBy(review => review.At)?.At ?? snapshot.AskedAt);
    }
}
