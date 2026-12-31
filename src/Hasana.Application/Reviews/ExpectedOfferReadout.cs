using Hasana.Application.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Application.Reviews;

/// <summary>The kinds on offer for an Expected deliverable, and the people and teams who may approve one.</summary>
public sealed record ExpectedOfferReadout(IReadOnlyList<DeliverableKind> Kinds, IReadOnlyList<PersonSummary> Approvers, IReadOnlyList<Team> Teams);
