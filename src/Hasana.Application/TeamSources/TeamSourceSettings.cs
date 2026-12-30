using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>Where team memberships come from, the group mappings, the groups seen recently and not yet mapped, and the teams with no members.</summary>
/// <param name="IsAskerAllowed">Whether a provider is connected that may sign in the admin asking.</param>
/// <param name="IsAskerInAdminGroup">Whether the last sign-in through the provider of the admin asking brought a group mapped to workspace admin.</param>
public sealed record TeamSourceSettings(
    TeamSource Source,
    bool IsProviderConnected,
    IReadOnlyList<MappedGroup> Mappings,
    IReadOnlyList<string> UnmappedGroups,
    IReadOnlyList<MemberlessTeam> MemberlessTeams,
    bool IsAskerAllowed,
    bool IsAskerInAdminGroup)
{
    /// <summary>The settings with another Team source.</summary>
    public TeamSourceSettings With(TeamSource source) => this with { Source = source };

    /// <summary>The settings with the group of <paramref name="mapping" /> mapped.</summary>
    public TeamSourceSettings With(MappedGroup mapping) => this with
    {
        Mappings = [.. Mappings, mapping],
        UnmappedGroups = UnmappedGroups.Where(group => group != mapping.Group).ToList(),
    };

    /// <summary>The settings without the mapping that has <paramref name="mappingId" />.</summary>
    public TeamSourceSettings Without(long mappingId) => this with { Mappings = Mappings.Where(mapping => mapping.Id != mappingId).ToList() };
}
