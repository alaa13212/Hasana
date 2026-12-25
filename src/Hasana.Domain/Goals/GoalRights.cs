using Hasana.Domain.Teams;

namespace Hasana.Domain.Goals;

/// <summary>What the person with <paramref name="Standing" /> may do with goals in the team tree <paramref name="Tree" />, each asked by the id of the goal's team, null for an Organisation goal.</summary>
public sealed record GoalRights(TeamTree Tree, WorkspaceStanding Standing)
{
    /// <summary>Whether the person may make a goal: a team's as its lead or a lead above, an Organisation goal as a workspace admin or a lead of a team with none above.</summary>
    public bool CanMake(long? teamId) =>
        teamId is { } id ? Tree.RightsIn(id, Standing).Has(TeamRight.Lead) : Standing.IsWorkspaceAdmin || Tree.IsTopLead(Standing);

    /// <summary>Whether the person may change a goal: a team's as someone who works on its projects, an Organisation goal as whoever makes one.</summary>
    public bool CanChange(long? teamId) => teamId is { } id ? CanWorkFor(id) : CanMake(null);

    /// <summary>Whether the person may delete a goal: whoever may make it, and a workspace admin.</summary>
    public bool CanDelete(long? teamId) => Standing.IsWorkspaceAdmin || CanMake(teamId);

    /// <summary>Whether the person, when active, may be a Goal owner: of a team's goal as someone who works on its projects, of an Organisation goal as a workspace admin or as more than a guest of any team.</summary>
    public bool CanOwn(long? teamId) =>
        teamId is { } id ? CanWorkFor(id) : Standing.IsWorkspaceAdmin || Standing.Roles.Values.Any(role => role != TeamRole.Guest);

    private bool CanWorkFor(long teamId) => Tree.RightsIn(teamId, Standing).Has(TeamRight.WorkOnProjects);
}
