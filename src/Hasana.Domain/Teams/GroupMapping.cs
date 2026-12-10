using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Teams;

/// <summary>A rule that members of one sign-in provider group hold a role in a team, or are workspace admins.</summary>
public sealed class GroupMapping
{
    /// <summary>The longest group name kept.</summary>
    public const int MAX_GROUP_LENGTH = 500;

    /// <summary>The change list's words for the target of a group mapping that makes members workspace admins.</summary>
    public const string WORKSPACE_ADMIN_TARGET = "WorkspaceAdmin";

    public long Id { get; set; }

    /// <summary>The group's name exactly as the sign-in provider sends it.</summary>
    [StringLength(MAX_GROUP_LENGTH)] public string Group { get; set; } = string.Empty;

    /// <summary>The id of the team the group's members belong to; null when the group's members are workspace admins.</summary>
    public long? TeamId { get; set; }

    /// <summary>The role the group's members hold in the team; null when the group's members are workspace admins.</summary>
    public TeamRole? Role { get; set; }

    public Team? Team { get; set; }

    /// <summary>Whether the group's members are workspace admins.</summary>
    public bool IsWorkspaceAdmin => TeamId is null;

    /// <summary>The group, then the role and the team's name or <see cref="WORKSPACE_ADMIN_TARGET" />, as the change list records this mapping.</summary>
    public string[] Describe(string? teamName) =>
        Role is { } role ? [Group, role.ToString(), teamName ?? string.Empty] : [Group, WORKSPACE_ADMIN_TARGET];

    /// <summary>
    ///     What belonging to <paramref name="groups" /> makes a person: a workspace admin when any group is mapped to it,
    ///     and in each team the strongest role its groups give.
    /// </summary>
    public static WorkspaceStanding StandingFor(IEnumerable<GroupMapping> mappings, IEnumerable<string> groups)
    {
        HashSet<string> own = groups.ToHashSet(StringComparer.Ordinal);
        GroupMapping[] matching = mappings.Where(mapping => own.Contains(mapping.Group)).ToArray();
        Dictionary<long, TeamRole> roles = matching
            .Where(mapping => mapping is { TeamId: not null, Role: not null })
            .GroupBy(mapping => mapping.TeamId!.Value)
            .ToDictionary(team => team.Key, team => team.Min(mapping => mapping.Role!.Value));
        return new WorkspaceStanding(matching.Any(mapping => mapping.IsWorkspaceAdmin), roles);
    }
}
