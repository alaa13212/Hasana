using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>A person who belongs to a team, with their role in it.</summary>
public sealed record TeamMember(long PersonId, string Name, TeamRole Role);
