using System.Text.Json.Serialization;
using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A deliverable as the pane shows it: how its current round stands, its reviewers, those it waits on, and every round.</summary>
public sealed record DeliverableView(
    long Id,
    string Name,
    bool IsOptional,
    ApprovalRule Rule,
    ReviewOutcome Outcome,
    bool IsOver,
    int Approvals,
    int ApprovalsNeeded,
    IReadOnlyList<ReviewerView> Reviewers,
    IReadOnlyList<PersonSummary> WaitingOn,
    IReadOnlyList<ReviewRoundView> Rounds,
    bool CanAnswer = false,
    bool CanResubmit = false,
    int? ApprovalsAsked = null,
    bool CanAttach = false,
    TeamSummary? Team = null,
    bool CanDecline = false,
    bool CanHand = false,
    bool CanRoute = false,
    bool IsPending = false,
    DateOnly? DueDate = null,
    bool IsLate = false,
    long? TypeId = null,
    VerdictNames? Verdicts = null,
    PullRequestView? PullRequest = null,
    DeliverableKindSummary? Kind = null,
    string Link = "")
{
    /// <summary>The round that stands approved, which is the current one; null while it is not approved.</summary>
    [JsonIgnore]
    public ReviewRoundView? ApprovedRound => Outcome == ReviewOutcome.Approved ? Rounds[^1] : null;

    /// <summary>What its heading is made of.</summary>
    [JsonIgnore]
    public HeadedDeliverable Named => new(Name, Kind?.Named);

    /// <summary>What it has to hand over for an Expected deliverable; null when it is sent back or its review is over.</summary>
    [JsonIgnore]
    public OfferedWork? Offered => OfferedWork.IsOffered(Outcome, IsOver) ? new OfferedWork(Link, Rounds[^1].Attachments is { Count: > 0 }, PullRequest is not null) : null;

    /// <summary>Whether the reader keeps a draft of a Verdict on it.</summary>
    public bool HasDraft { get; init; }

    /// <summary>Whether the review does without it since an Expected deliverable let go of it, while it was not approved.</summary>
    public bool IsSetAside { get; init; }

    /// <summary>Whether the reader may give another verdict in place of the one they gave on the current round.</summary>
    public bool CanChangeVerdict { get; init; }

    /// <summary>Whether it cannot be approved without a reviewer who is deactivated or the assignee whose own work it is, until somebody else is asked.</summary>
    public bool IsStalled { get; init; }

    /// <summary>What its request needs while the assignee whose own work it is stalls it; null otherwise.</summary>
    public StalledRequest? StalledByAssignee { get; init; }

    /// <summary>Whether the account of the current round's Author is deactivated.</summary>
    public bool IsAuthorDeactivated { get; init; }

    /// <summary>The leads who have the move while it is stalled and its Author is deactivated, by name; none otherwise or when no team has one.</summary>
    public IReadOnlyList<PersonSummary> StallLeads { get; init; } = [];

    /// <summary>The Required reviewers who can no longer review and whom nobody stands in for: those the round that waits goes without, or the next one would when the reader may ask for it.</summary>
    public IReadOnlyList<PersonSummary> UnableRequired { get; init; } = [];

    /// <summary>The other reviewers who can no longer review, whom the next round the reader may ask for leaves out.</summary>
    public IReadOnlyList<PersonSummary> LeftOut { get; init; } = [];

    /// <summary>Who declined to review the round that waits and was not asked again.</summary>
    public IReadOnlyList<ReviewDeclineView> Declines { get; init; } = [];

    /// <summary>Where an Expected deliverable stands that follows its review.</summary>
    [JsonIgnore]
    public ExpectedState ExpectedState => VerdictRule.ExpectedStateOf(Outcome, IsOver);

    /// <summary>Whether GitHub gives the verdict on the round that waits.</summary>
    [JsonIgnore]
    public bool IsLeftToGitHub => IsPending && PullRequest is { IsDeciding: true };

    /// <summary>Its pull request while nobody in Hasana was named to review it instead of GitHub; null for any other work.</summary>
    [JsonIgnore]
    public PullRequestView? PullRequestLeftToGitHub => Reviewers.Count == 0 && Team is null ? PullRequest : null;

    /// <summary>Whether its round waits while nobody is asked to answer, until its Author asks someone.</summary>
    [JsonIgnore]
    public bool IsUnasked => IsPending && !IsLeftToGitHub && !IsStalled && Team is null && WaitingOn.Count == 0;

    /// <summary>The reviewers the next round asks again.</summary>
    [JsonIgnore]
    public IEnumerable<ReviewerView> AskedAgain => Reviewers.Where(reviewer => !reviewer.IsDeactivated && LeftOut.Concat(UnableRequired).All(person => person.Id != reviewer.Person.Id));

    /// <summary>Whether the assignee with <paramref name="personId" /> stays one of its reviewers though it is their own work.</summary>
    public bool KeepsReviewer(long personId) => Reviewers.Any(reviewer => reviewer.IsKept && reviewer.Person.Id == personId);

    /// <summary>Whether <paramref name="terms" /> are refused in place of what is asked, needing fewer Approves while the assignee stalls it.</summary>
    public bool IsMoreThan(DeliverableTerms terms) => IsStalled && StalledByAssignee is { } stalled && stalled.IsMoreThan(terms);

    /// <summary>Whether asking somebody else is up to the person with <paramref name="personId" /> while it is stalled, provided they may change it: one of <see cref="StallLeads" />, or anybody when there are none.</summary>
    public bool IsStallMoveOf(long? personId) => IsStalled && (StallLeads.Count == 0 || StallLeads.Any(lead => lead.Id == personId));

    /// <summary>
    ///     The view of <paramref name="deliverable" /> as <paramref name="reading" /> reads it, which needs its team, kind, reviewers, and rounds
    ///     with their authors, verdicts and attachments loaded.
    /// </summary>
    public static DeliverableView From(Deliverable deliverable, ReviewReading reading)
    {
        List<ReviewReviewer> reviewers = deliverable.Reviewers
            .OrderBy(reviewer => reviewer.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(reviewer => reviewer.PersonId)
            .ToList();
        HashSet<long> waiting = deliverable.IsPending ? deliverable.WaitingOn.ToHashSet() : [];
        DeliverableRights rights = deliverable.RightsFor(reading.Viewer);
        ReviewRound current = deliverable.CurrentRound;
        return new DeliverableView(deliverable.Id, deliverable.Name, deliverable.IsOptional, deliverable.Rule, deliverable.Outcome, deliverable.IsOver,
            deliverable.Approvals, deliverable.ApprovalsNeeded,
            reviewers.Select(reviewer => ReviewerView.From(reviewer, new ReviewedDeliverable(deliverable, reading.Required))).ToList(),
            reviewers.Where(reviewer => waiting.Contains(reviewer.PersonId)).Select(reviewer => PersonSummary.From(reviewer.Person)).ToList(),
            deliverable.Rounds.Select(round => ReviewRoundView.From(round, new RoundReading(rights.CanAttach && round == current, reading.Texts))).ToList(),
            rights.CanAnswer,
            rights.CanResubmit, deliverable.ApprovalsAsked, rights.CanAttach,
            deliverable.Team is null ? null : TeamSummary.From(deliverable.Team),
            rights.CanDecline, rights.CanHand, rights.CanRoute, deliverable.IsPending, current.DueDate,
            !reading.Viewer.IsTaskClosed && deliverable.IsReviewLate(reading.Today), deliverable.TypeId, deliverable.Verdicts,
            deliverable.PullRequest is null ? null : PullRequestView.From(deliverable),
            deliverable.Kind is null ? null : DeliverableKindSummary.From(deliverable.Kind), deliverable.Link)
        {
            HasDraft = reading.HasDraft,
            IsSetAside = deliverable.IsSetAside,
            CanChangeVerdict = rights.CanChangeVerdict,
            IsStalled = deliverable.IsStalled && !reading.Viewer.IsTaskClosed,
            StalledByAssignee = deliverable.StalledByAssignee,
            IsAuthorDeactivated = current.Author.IsDeactivated,
            StallLeads = deliverable.IsLeftToLeads(reading.Viewer.IsTaskClosed) ? reading.StallLeads : [],
            UnableRequired = reading.UnableRequired,
            Declines = deliverable.IsPending ? reading.Declines.Where(decline => !deliverable.IsReviewer(decline.Person.Id)).ToList() : [],
            LeftOut = reviewers.Where(reviewer => reading.LeftOutIds.Contains(reviewer.PersonId) && reading.UnableRequired.All(person => person.Id != reviewer.PersonId)).Select(reviewer => PersonSummary.From(reviewer.Person)).ToList(),
        };
    }

    /// <summary>The view of what <paramref name="form" /> asks for the first time, waiting for everyone it names, with what <paramref name="asking" /> holds.</summary>
    public static DeliverableView Asked(DeliverableForm form, DeliverableAsking asking)
    {
        ApprovalTerms terms = new(form.Rule, asking.Reviewers.Count + (asking.Team is null ? 0 : 1), form.ApprovalsAsked);
        return new DeliverableView(asking.Id, asking.Name, form.IsOptional, form.Rule, ReviewOutcome.Pending, IsOver: false, Approvals: 0, VerdictRule.ApprovalsNeeded(terms),
            asking.Reviewers.Select(ReviewerView.Asked).ToList(), asking.Reviewers,
            [ReviewRoundView.Started(asking.Author, asking.At).DueOn(form.DueDate)],
            ApprovalsAsked: form.ApprovalsAsked, Team: asking.Team, IsPending: true, DueDate: form.DueDate, TypeId: form.TypeId, Kind: asking.Kind, Link: form.Link);
    }

    /// <summary>The deliverable whose current round has <paramref name="note" /> of its Author's to the reviewers.</summary>
    public DeliverableView Noting(string note) => this with { Rounds = [.. Rounds.SkipLast(1), Rounds[^1].Noting(note)] };

    /// <summary>The deliverable with <paramref name="verdict" /> given by its reader, who answers no more unless it is a comment, which as a change takes back what they gave; as it is when it holds that verdict.</summary>
    public DeliverableView Answered(VerdictView verdict)
    {
        if (!(verdict.IsChange ? CanChangeVerdict : CanAnswer) || Rounds[^1].Verdicts.Any(given => given.Reviewer.Id == verdict.Reviewer.Id && given.Verdict == verdict.Verdict && given.At >= verdict.At))
            return this;

        ReviewRoundView round = Rounds[^1].Answered(verdict);
        DeliverableView answered = this with { Rounds = [.. Rounds.SkipLast(1), round] };
        if (verdict is { Verdict: Verdict.Comment, IsChange: false })
            return answered;

        List<ReviewerView> reviewers = Reviewers.Select(reviewer => reviewer.Person.Id == verdict.Reviewer.Id ? reviewer.Answering(verdict.Verdict == Verdict.Comment ? null : verdict.Verdict) : reviewer).ToList();
        int approvals = reviewers.Count(reviewer => reviewer.Standing == Verdict.Approve);
        List<Verdict> counted = [.. round.Verdicts.Where(given => given.IsObjection).Select(given => given.Verdict), .. Enumerable.Repeat(Verdict.Approve, approvals)];
        ReviewOutcome outcome = VerdictRule.Decide(counted, ApprovalsNeeded);
        DeliverableView counting = answered with { Reviewers = reviewers, Approvals = approvals };
        return (verdict.IsChange ? counting.Waiting() : counting).Decided(Team is not null && outcome == ReviewOutcome.Approved ? ReviewOutcome.Pending : outcome).LeftBy(verdict.Verdict == Verdict.Comment ? null : verdict.Reviewer.Id);
    }

    /// <summary>The deliverable once its reader declined to review it, as <paramref name="decline" /> says.</summary>
    public DeliverableView Declined(ReviewDeclineView decline) => Without(decline.Person.Id) with { Declines = [.. Declines, decline] };

    /// <summary>The deliverable with <paramref name="person" /> as its reviewer in place of its reader, whose id is <paramref name="readerId" />.</summary>
    public DeliverableView HandedTo(PersonSummary person, long readerId) => CanHand ? Without(readerId).AwaitingAlso(person) : this;

    /// <summary>The deliverable with <paramref name="person" /> as a reviewer its team's request was routed to.</summary>
    public DeliverableView RoutedTo(PersonSummary person) => CanRoute ? AwaitingAlso(person) with { Team = null, CanRoute = false } : this;

    /// <summary>The deliverable as <paramref name="form" /> changes what is asked of it, with whom <paramref name="asking" /> names.</summary>
    public DeliverableView Changed(DeliverableForm form, DeliverableAsking asking)
    {
        IEnumerable<PersonSummary> known = Reviewers.Select(reviewer => reviewer.Person).Concat(asking.Reviewers).DistinctBy(person => person.Id);
        List<ReviewerView> reviewers = known.Where(person => form.ReviewerIds.Contains(person.Id))
            .Select(person => Reviewers.FirstOrDefault(reviewer => reviewer.Person.Id == person.Id) ?? ReviewerView.Asked(person))
            .ToList();
        return this with
        {
            Name = form.Name,
            IsOptional = form.IsOptional,
            Rule = form.Rule,
            ApprovalsAsked = form.ApprovalsAsked,
            Reviewers = reviewers,
            WaitingOn = IsPending ? reviewers.Where(reviewer => reviewer.IsWaitedFor).Select(reviewer => reviewer.Person).ToList() : WaitingOn,
            Team = asking.Team,
            DueDate = form.DueDate ?? DueDate,
            Link = form.Link,
            IsStalled = false,
            Declines = Declines.Where(decline => !form.ReviewerIds.Contains(decline.Person.Id)).ToList(),
        };
    }

    /// <summary>The deliverable submitted again as <paramref name="round" />, waiting for all its reviewers who can still review.</summary>
    public DeliverableView Resubmitted(ReviewRoundView round) => !CanResubmit ? this : this with
    {
        Rounds = [.. Rounds, round],
        Outcome = ReviewOutcome.Pending,
        IsOver = false,
        IsPending = true,
        IsLate = false,
        DueDate = round.DueDate,
        Approvals = 0,
        Reviewers = AskedAgain.Select(reviewer => reviewer.Answering(null)).ToList(),
        WaitingOn = AskedAgain.Select(reviewer => reviewer.Person).ToList(),
        LeftOut = [],
        Declines = [],
        CanResubmit = false,
        CanAttach = false,
    };

    /// <summary>The deliverable once its review was taken back, which nobody answers.</summary>
    public DeliverableView TakenBack() => this with { IsOver = true, IsPending = false, IsStalled = false, IsLate = false, WaitingOn = [], CanAnswer = false, CanDecline = false, CanHand = false, CanRoute = false, CanAttach = false };

    /// <summary>The deliverable once an Expected deliverable let go of it, which the review does without.</summary>
    public DeliverableView SetAside() => TakenBack() with { IsOptional = true, IsSetAside = true };

    private DeliverableView Decided(ReviewOutcome outcome) => outcome == ReviewOutcome.Pending ? this : this with { Outcome = outcome, IsPending = false, IsStalled = false, IsLate = false, WaitingOn = [] };

    /// <summary>The deliverable as its round waits for every reviewer without a verdict that counts, until it is decided.</summary>
    private DeliverableView Waiting() => this with
    {
        Outcome = ReviewOutcome.Pending,
        IsOver = false,
        IsPending = true,
        CanResubmit = false,
        CanChangeVerdict = false,
        WaitingOn = Reviewers.Where(reviewer => reviewer.IsWaitedFor).Select(reviewer => reviewer.Person).ToList(),
    };

    private DeliverableView Without(long readerId) => LeftBy(readerId) with { Reviewers = Reviewers.Where(reviewer => reviewer.Person.Id != readerId).ToList() };

    private DeliverableView LeftBy(long? readerId) => this with
    {
        WaitingOn = WaitingOn.Where(person => person.Id != readerId).ToList(),
        CanAnswer = false,
        CanDecline = false,
        CanHand = false,
        HasDraft = false,
    };

    private DeliverableView AwaitingAlso(PersonSummary person) => this with { Reviewers = [.. Reviewers, ReviewerView.Asked(person)], WaitingOn = [.. WaitingOn, person] };
}
