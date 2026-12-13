using Hasana.Domain.Teams;

namespace Hasana.Domain.Tasks;

/// <summary>The rules for acting on a task that waits in a team's Intake.</summary>
public static class TriageRule
{
    /// <summary>Whether someone with <paramref name="rights" /> in the team triages its Intake: its lead and Dispatchers, and those of a team above.</summary>
    public static bool MayTriage(TeamRights rights) => rights.Has(TeamRight.Dispatch);

    /// <summary>Whether someone with <paramref name="rights" /> in the team claims from its Intake: a member of the team itself, while it allows claiming.</summary>
    public static bool MayClaim(TeamRights rights, bool isClaimingAllowed) => isClaimingAllowed && rights.Role == TeamRole.Member;
}
