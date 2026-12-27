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

    /// <summary>The options that name <paramref name="askable" /> for deliverables of <paramref name="kinds" />.</summary>
    public static ReviewRequestOptions From(AskableReviewers askable, IReadOnlyList<DeliverableKindView> kinds) =>
        new(askable.Candidates, askable.Required, askable.Teams, askable.Types, kinds) { SuggestedId = askable.SuggestedId };

    /// <summary><paramref name="asking" /> with everyone and everything the ids of <paramref name="form" /> stand for among the options.</summary>
    public DeliverableAsking Naming(DeliverableForm form, DeliverableAsking asking) => asking with
    {
        Reviewers = Candidates.Concat(Required).DistinctBy(person => person.Id).Where(person => form.ReviewerIds.Contains(person.Id)).ToList(),
        Team = Teams.FirstOrDefault(team => team.Id == form.TeamId),
        Name = Types.FirstOrDefault(type => type.Id == form.TypeId)?.Name ?? form.Name,
        Kind = Kinds.FirstOrDefault(kind => kind.Id == form.KindId) is { } kind ? DeliverableKindSummary.From(kind) : null,
    };
}

/// <summary>Whom a review of a task may be asked of, and with which Review types, each as <see cref="ReviewRequestOptions" /> names it.</summary>
public readonly record struct AskableReviewers(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required, IReadOnlyList<TeamSummary> Teams, IReadOnlyList<OfferedReviewType> Types, long? SuggestedId);
