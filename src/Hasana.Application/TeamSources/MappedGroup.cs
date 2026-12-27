using System.Linq.Expressions;
using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>A group mapping: its group and the role it gives in a team; workspace admin when it names no team.</summary>
public sealed record MappedGroup(long Id, string Group, long? TeamId, string? TeamName, TeamRole? Role)
{
    /// <summary>A group mapping, as the database reads it.</summary>
    public static readonly Expression<Func<GroupMapping, MappedGroup>> FROM_MAPPING = mapping =>
        new MappedGroup(mapping.Id, mapping.Group, mapping.TeamId, mapping.Team == null ? null : mapping.Team.Name, mapping.Role);

    /// <summary>The mapping <paramref name="form" /> makes to the team named <paramref name="teamName" />, before the server answers.</summary>
    public static MappedGroup From(GroupMappingForm form, string? teamName) => form.IsWorkspaceAdmin
        ? new MappedGroup(0, form.Group.Trim(), null, null, null)
        : new MappedGroup(0, form.Group.Trim(), form.TeamId, teamName, form.Role);
}
