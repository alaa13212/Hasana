using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Teams;

/// <summary>A change of one policy of a team, with its value before and after.</summary>
internal readonly record struct PolicyEdit(long TeamId, TeamPolicy Policy, string[] From, string[] To);
