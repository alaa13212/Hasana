using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>Where team memberships come from, the group mappings, the groups seen recently and not yet mapped, and the teams with no members.</summary>
/// <param name="IsProviderConnected">Whether a sign-in provider is connected, which the provider's groups need.</param>
public sealed record TeamSourceSettings(
    TeamSource Source,
    bool IsProviderConnected,
    IReadOnlyList<MappedGroup> Mappings,
    IReadOnlyList<string> UnmappedGroups,
    IReadOnlyList<MemberlessTeam> MemberlessTeams);
