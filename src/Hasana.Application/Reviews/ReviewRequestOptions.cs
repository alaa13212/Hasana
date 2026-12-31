using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, those among them the owning project requires, the teams they may route through, the Review types the task offers, and the deliverable kinds it offers.</summary>
public sealed record ReviewRequestOptions(
    IReadOnlyList<PersonSummary> Candidates,
    IReadOnlyList<PersonSummary> Required,
    IReadOnlyList<TeamSummary> Teams,
    IReadOnlyList<OfferedReviewType> Types,
    IReadOnlyList<DeliverableKindView> Kinds)
{
    /// <summary>Nothing to offer, as when the caller may not ask for a review of the task.</summary>
    public static ReviewRequestOptions None { get; } = new([], [], [], [], []);

    /// <summary>The id of the one among <see cref="Candidates" /> the caller most likely asks; null when nobody stands out.</summary>
    public long? SuggestedId { get; init; }

    /// <summary>The ids of those among <see cref="Candidates" />, <see cref="Approvers" /> and <see cref="Required" /> who may not read the task until they are asked.</summary>
    public IReadOnlyList<long> OutsiderIds { get; init; } = [];

    /// <summary>The approvers named on Expected deliverables of the task who may be asked now, each only about the ones that name them.</summary>
    public IReadOnlyList<PersonSummary> Approvers { get; init; } = [];

    /// <summary>The Required reviewers who can no longer review.</summary>
    public IReadOnlyList<PersonSummary> UnableRequired { get; init; } = [];

    /// <summary>Those asked in place of a Required reviewer.</summary>
    public IReadOnlyList<StandIn> StandIns { get; init; } = [];

    /// <summary>The options that name <paramref name="askable" /> for deliverables of <paramref name="kinds" />.</summary>
    public static ReviewRequestOptions From(AskableReviewers askable, IReadOnlyList<DeliverableKindView> kinds) =>
        new(askable.Candidates, askable.Required, askable.Teams, askable.Types, kinds)
        {
            SuggestedId = askable.SuggestedId,
            OutsiderIds = askable.OutsiderIds,
            Approvers = askable.Approvers,
            UnableRequired = askable.UnableRequired,
            StandIns = askable.StandIns,
        };

    /// <summary>The ids of those required on the deliverable with <paramref name="deliverableId" />, null for a new one, none of them one of <paramref name="ownerIds" />, whose own work it is: each Required reviewer, or whoever stands in for them.</summary>
    public IReadOnlyList<long> RequiredOn(long? deliverableId, IReadOnlyCollection<long> ownerIds)
    {
        List<StandIn> standIns = StandInsOn(deliverableId, ownerIds).ToList();
        return Required.Select(person => person.Id).Where(id => !ownerIds.Contains(id) && standIns.TrueForAll(standIn => standIn.RequiredId != id))
            .Concat(standIns.Select(standIn => standIn.Person.Id))
            .Distinct()
            .ToList();
    }

    /// <summary>The Required reviewers who can no longer review the deliverable with <paramref name="deliverableId" />, null for a new one, none of them one of <paramref name="ownerIds" />, whose own work it is, and have nobody standing in for them.</summary>
    public IReadOnlyList<PersonSummary> UnableOn(long? deliverableId, IReadOnlyCollection<long> ownerIds) =>
        UnableRequired.Where(person => !ownerIds.Contains(person.Id) && StandInsOn(deliverableId, ownerIds).All(standIn => standIn.RequiredId != person.Id)).ToList();

    /// <summary><paramref name="asking" /> with everyone and everything the ids of <paramref name="form" /> stand for among the options.</summary>
    public DeliverableAsking Naming(DeliverableForm form, DeliverableAsking asking) => asking with
    {
        Reviewers = Candidates.Concat(Approvers).Concat(Required).Concat(StandIns.Select(standIn => standIn.Person)).DistinctBy(person => person.Id).Where(person => form.ReviewerIds.Contains(person.Id)).ToList(),
        Team = Teams.FirstOrDefault(team => team.Id == form.TeamId),
        Name = Types.FirstOrDefault(type => type.Id == form.TypeId)?.Name ?? form.Name,
        Kind = Kinds.FirstOrDefault(kind => kind.Id == form.KindId) is { } kind ? DeliverableKindSummary.From(kind) : null,
    };

    /// <summary>Those standing in on the deliverable with <paramref name="deliverableId" /> while it is the own work of those with <paramref name="ownerIds" />.</summary>
    private IEnumerable<StandIn> StandInsOn(long? deliverableId, IReadOnlyCollection<long> ownerIds) =>
        StandIns.Where(standIn => standIn.DeliverableId == deliverableId && !ownerIds.Contains(standIn.Person.Id) && !ownerIds.Contains(standIn.RequiredId));
}

/// <summary>Whom a review of a task may be asked of, and with which Review types, each as <see cref="ReviewRequestOptions" /> names it.</summary>
public readonly record struct AskableReviewers(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required, IReadOnlyList<TeamSummary> Teams, IReadOnlyList<OfferedReviewType> Types)
{
    public long? SuggestedId { get; init; }

    public required IReadOnlyList<long> OutsiderIds { get; init; }

    public required IReadOnlyList<PersonSummary> Approvers { get; init; }

    public required IReadOnlyList<PersonSummary> UnableRequired { get; init; }

    public required IReadOnlyList<StandIn> StandIns { get; init; }
}
