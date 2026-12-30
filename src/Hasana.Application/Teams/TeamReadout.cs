using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>What is read beside a team to sum it up: what the reader may do to it, and the memberships of its people who are not deactivated, with the people loaded.</summary>
public sealed record TeamReadout(TeamRights Rights, IReadOnlyCollection<TeamMembership> Memberships);
