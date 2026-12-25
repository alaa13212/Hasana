using Hasana.Application.Refusals;

namespace Hasana.Application.Teams;

/// <summary>Why a team can not be deleted or retired: <see cref="Refusal.TeamNotEmpty" /> or <see cref="Refusal.TeamHasOpenWork" />, and what is in the way.</summary>
public sealed record TeamRemovalRefusal(Refusal Reason, IReadOnlyList<TeamHindrance> Hindrances);
