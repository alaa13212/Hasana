using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>What mapping a sign-in provider group asks: its name, then workspace admin or a role in a team.</summary>
public sealed class GroupMappingForm
{
    [RequiredText(Refusal.MissingGroupName, GroupMapping.MAX_GROUP_LENGTH)]
    public string Group { get; set; } = string.Empty;

    /// <summary>Whether the group's members are workspace admins, rather than holding a role in a team.</summary>
    public bool IsWorkspaceAdmin { get; set; }

    /// <summary>The id of the team the group's members belong to, unless they are workspace admins.</summary>
    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam, Unless = nameof(IsWorkspaceAdmin))]
    public long? TeamId { get; set; }

    /// <summary>The role the group's members hold in the team, unless they are workspace admins.</summary>
    [DefinedValue(Refusal.UnknownRole)]
    public TeamRole Role { get; set; } = TeamRole.Member;
}
