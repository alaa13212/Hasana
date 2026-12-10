using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>A group mapping: its group and the role it gives in a team; workspace admin when it names no team.</summary>
public sealed record MappedGroup(long Id, string Group, long? TeamId, string? TeamName, TeamRole? Role);
