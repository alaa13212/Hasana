namespace Hasana.Domain.Teams;

/// <summary>The workspace's single-parent team tree, which answers what a person may do to each of its teams.</summary>
public sealed class TeamTree
{
    private readonly Dictionary<long, long?> _parents;

    public IReadOnlyCollection<long> TeamIds => _parents.Keys;

    public TeamTree(IEnumerable<TeamNode> teams) => _parents = teams.ToDictionary(team => team.Id, team => team.ParentId);

    public bool Contains(long teamId) => _parents.ContainsKey(teamId);

    /// <summary>The ids of the teams above <paramref name="teamId" />, its parent first and the top of the tree last.</summary>
    public IEnumerable<long> AncestorsOf(long teamId)
    {
        long? parent = _parents.GetValueOrDefault(teamId);
        for (int depth = 0; parent is { } id && depth < _parents.Count; depth++)
        {
            yield return id;
            parent = _parents.GetValueOrDefault(id);
        }
    }

    /// <summary>The ids of <paramref name="teamId" /> and the teams above it, itself first.</summary>
    public long[] SelfAndAbove(long teamId) => AncestorsOf(teamId).Prepend(teamId).ToArray();

    /// <summary>The ids of <paramref name="teamId" /> and every team below it, at any depth; empty when the tree holds no such team.</summary>
    public IReadOnlyList<long> SelfAndBelow(long teamId) => Contains(teamId) ? _parents.Keys.Where(id => IsSameOrBelow(id, teamId)).ToList() : [];

    /// <summary>Whether <paramref name="teamId" /> is <paramref name="otherId" /> or anywhere below it.</summary>
    public bool IsSameOrBelow(long teamId, long otherId) => teamId == otherId || AncestorsOf(teamId).Contains(otherId);

    /// <summary>Whether the person with <paramref name="standing" /> is a lead of a team with no team above it.</summary>
    public bool IsTopLead(WorkspaceStanding standing) =>
        standing.Roles.Any(held => held.Value == TeamRole.Lead && _parents.TryGetValue(held.Key, out long? parent) && parent is null);

    /// <summary>The ids of the teams the person with <paramref name="standing" /> has every one of <paramref name="rights" /> in.</summary>
    public long[] TeamsWith(TeamRight rights, WorkspaceStanding standing) => TeamIds.Where(id => RightsIn(id, standing).Has(rights)).ToArray();

    /// <summary>What a person holding <paramref name="memberships" />, and no workspace admin, may do to <paramref name="teamId" />.</summary>
    public TeamRights RightsIn(long teamId, IEnumerable<TeamMembership> memberships) =>
        RightsIn(teamId, new WorkspaceStanding(false, memberships.ToDictionary(membership => membership.TeamId, membership => membership.Role)));

    /// <summary>
    ///     What the person with <paramref name="standing" /> may do to <paramref name="teamId" />: leads and Dispatchers of
    ///     the team or a team above act as its lead and Dispatcher, leads and workspace admins manage its members and
    ///     sub-teams, admins move it, those who are more than a guest of it or of a team above, and admins, see its Workload and Report, and its leads, Dispatchers and members work on its projects.
    /// </summary>
    public TeamRights RightsIn(long teamId, WorkspaceStanding standing)
    {
        if (!Contains(teamId))
            return TeamRights.NONE;

        TeamRole? role = standing.Roles.TryGetValue(teamId, out TeamRole own) ? own : null;
        TeamRole[] rolesAbove = AncestorsOf(teamId).Where(standing.Roles.ContainsKey).Select(id => standing.Roles[id]).ToArray();
        bool isLead = role == TeamRole.Lead || rolesAbove.Contains(TeamRole.Lead);
        bool isDispatcher = isLead || role == TeamRole.Dispatcher || rolesAbove.Contains(TeamRole.Dispatcher);
        bool canManage = isLead || standing.IsWorkspaceAdmin;
        bool canWorkOnProjects = isDispatcher || role == TeamRole.Member;
        bool isNonGuestInTree = role is not (null or TeamRole.Guest) || rolesAbove.Any(above => above != TeamRole.Guest);
        TeamRight rights = (isNonGuestInTree || standing.IsWorkspaceAdmin ? TeamRight.SeeWorkload : TeamRight.None)
                           | (isLead ? TeamRight.Lead : TeamRight.None)
                           | (isDispatcher ? TeamRight.Dispatch : TeamRight.None)
                           | (canManage ? TeamRight.ManageMembers | TeamRight.CreateSubTeam : TeamRight.None)
                           | (standing.IsWorkspaceAdmin ? TeamRight.Move : TeamRight.None)
                           | (canWorkOnProjects ? TeamRight.WorkOnProjects : TeamRight.None);
        return new TeamRights(role, rights);
    }
}
