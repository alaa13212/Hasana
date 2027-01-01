using System.Text.Json.Serialization;
using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>
///     A task's Work review as its pane shows it: what its deliverables come to, whether it was withdrawn before it was decided, each
///     deliverable, and what the caller may do.
/// </summary>
public sealed record WorkReviewView(
    ReviewOutcome Outcome,
    bool IsWithdrawn,
    IReadOnlyList<DeliverableView> Deliverables,
    bool CanChange = false,
    bool CanCancel = false)
{
    /// <summary>A review before anything is asked.</summary>
    public static WorkReviewView Empty { get; } = new(ReviewOutcome.Pending, IsWithdrawn: false, []);

    /// <summary>The Required reviewers whom a deliverable that waits goes without.</summary>
    [JsonIgnore]
    public IReadOnlyList<PersonSummary> UnableRequired => Deliverables.Where(deliverable => deliverable.IsPending).SelectMany(deliverable => deliverable.UnableRequired).DistinctBy(person => person.Id).ToList();

    /// <summary>Whether the Approves given so far count once the work is submitted again.</summary>
    public bool ShouldCountEarlierApprovals { get; init; }

    /// <summary>Who cancelled the request for the rounds as they stand; null for nobody.</summary>
    public PersonSummary? CancelledBy { get; init; }

    /// <summary>The ids of the Review types whose deliverables wait.</summary>
    [JsonIgnore]
    public IReadOnlyList<long> WaitingTypeIds => Deliverables.Where(deliverable => deliverable.IsPending).Select(deliverable => deliverable.TypeId).OfType<long>().ToList();

    /// <summary>How many of the deliverables that are not optional are approved, out of all of those; none needed once withdrawn.</summary>
    [JsonIgnore]
    public ReviewProgress Progress => IsWithdrawn
        ? default
        : new ReviewProgress(
            Deliverables.Count(deliverable => !deliverable.IsOptional && deliverable.Outcome == ReviewOutcome.Approved),
            Deliverables.Count(deliverable => !deliverable.IsOptional));

    /// <summary>The view of <paramref name="review" /> with what <paramref name="readout" /> read beside it.</summary>
    public static WorkReviewView From(WorkReview review, WorkReviewReadout readout) =>
        new(review.Outcome, review.IsWithdrawn, readout.Deliverables, readout.Rights.CanChange, readout.Rights.CanCancel)
        {
            ShouldCountEarlierApprovals = readout.ShouldCountEarlierApprovals,
            CancelledBy = readout.CancelledBy,
        };

    /// <summary>What heads the deliverable with <paramref name="deliverableId" /> among those of the review.</summary>
    public DeliverableHeading HeadingOf(long deliverableId) =>
        DeliverableHeading.ListOf(Deliverables.Select(deliverable => deliverable.Named).ToList())[Deliverables.TakeWhile(deliverable => deliverable.Id != deliverableId).Count()];

    /// <summary>The review with <paramref name="deliverables" />, and what they come to together.</summary>
    public WorkReviewView With(IReadOnlyList<DeliverableView> deliverables)
    {
        List<ReviewOutcome> outcomes = deliverables.Where(deliverable => !deliverable.IsOptional).Select(deliverable => deliverable.Outcome).ToList();
        ReviewOutcome outcome = outcomes.Contains(ReviewOutcome.Rejected) ? ReviewOutcome.Rejected
            : outcomes.Contains(ReviewOutcome.ChangesRequested) ? ReviewOutcome.ChangesRequested
            : outcomes.Count > 0 && outcomes.All(own => own == ReviewOutcome.Approved) ? ReviewOutcome.Approved
            : ReviewOutcome.Pending;
        return this with { Deliverables = deliverables, Outcome = outcome };
    }

    /// <summary>The review with what <paramref name="change" /> makes of the deliverable with <paramref name="deliverableId" />.</summary>
    public WorkReviewView Changing(long deliverableId, Func<DeliverableView, DeliverableView> change) =>
        With(Deliverables.Select(deliverable => deliverable.Id == deliverableId ? change(deliverable) : deliverable).ToList());

    /// <summary>The review as Expected deliverables that stood as <paramref name="before" /> says and stand as <paramref name="after" /> says now leave it: without those they let go of, unless approved.</summary>
    public WorkReviewView LetGo(ExpectedDeliverablesView before, ExpectedDeliverablesView after) => this with
    {
        Deliverables = Deliverables.Select(deliverable => deliverable.Outcome != ReviewOutcome.Approved && before.StandingAs(deliverable.Id) is not null && after.StandingAs(deliverable.Id) is null
            ? deliverable.SetAside()
            : deliverable).ToList(),
    };

    /// <summary>The review once <paramref name="person" /> cancelled its request.</summary>
    public WorkReviewView Cancelled(PersonSummary person) => this with { IsWithdrawn = true, CancelledBy = person, CanChange = false, CanCancel = false, Deliverables = Deliverables.Select(deliverable => deliverable.TakenBack()).ToList() };

    /// <summary>The review with those of <paramref name="asked" /> beside those it has, save one with the same id; not again those it holds under their name by now that are none of <paramref name="standingIds" />, which it had as they were asked.</summary>
    public WorkReviewView Joining(IReadOnlyList<DeliverableView> asked, IReadOnlyCollection<long> standingIds)
    {
        List<DeliverableView> added = asked.Where(part => !Deliverables.Any(own => own.IsPending && own.Id != part.Id && !standingIds.Contains(own.Id) && own.TypeId is null && own.Name == part.Name && own.Rounds[^1].Author.Id == part.Rounds[^1].Author.Id)).ToList();
        return (this with { IsWithdrawn = false, CancelledBy = null }).With([.. Deliverables.Where(own => added.All(part => part.Id != own.Id)), .. added]);
    }

    /// <summary>The review with those of <paramref name="asked" /> it does not wait for yet, each in place of the one of the same Review type.</summary>
    public WorkReviewView Asking(IReadOnlyList<DeliverableView> asked)
    {
        List<DeliverableView> added = asked.Where(part => !Deliverables.Any(own => own.IsPending && own.TypeId == part.TypeId)).ToList();
        return (this with { IsWithdrawn = false, CancelledBy = null }).With([.. Deliverables.Where(own => added.All(part => part.TypeId != own.TypeId)), .. added]);
    }
}
