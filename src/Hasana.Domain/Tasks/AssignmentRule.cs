using Hasana.Domain.Teams;

namespace Hasana.Domain.Tasks;

/// <summary>The rule for assigning a person to a team's task.</summary>
public static class AssignmentRule
{
    /// <summary>Whether someone with <paramref name="assigner" /> rights assigns in a team: a lead or Dispatcher always, a member unless the team is lead-only, a Guest or outsider only through a lead or Dispatcher role in a team above.</summary>
    public static bool MayAssign(TeamRights assigner, bool isLeadOnly)
    {
        if (assigner.Has(TeamRight.Dispatch))
            return true;

        return !isLeadOnly && assigner.Role == TeamRole.Member;
    }

    /// <summary>Whether a team with a Form requirement takes a task from someone with <paramref name="assigner" /> rights in it only through a Form: from an agent always, from anyone else unless they belong to the team as more than a Guest, or lead or dispatch above it.</summary>
    public static bool NeedsForm(TeamRights assigner, bool isAgent) => isAgent || !MayAssign(assigner, isLeadOnly: false);

    /// <summary>Whether the person with <paramref name="personId" /> may return a task assigned to <paramref name="assigneeId" /> to its team's Intake or hand it off to another team: only the assignee does, never an Actor that is no person.</summary>
    public static bool MayPassOn(long? assigneeId, long? personId) => personId is not null && assigneeId == personId;

    /// <summary>Why the assigner may not assign the person, or null when they may.</summary>
    public static AssignmentDenial? Check(AssignmentAttempt attempt)
    {
        if (!MayAssign(attempt.Assigner, attempt.IsLeadOnly))
            return AssignmentDenial.AssignerNotAllowed;

        return CheckAssignee(attempt.AssigneeRole);
    }

    /// <summary>Why a person with <paramref name="role" /> in a team, null for none, may not be assigned its tasks, or null when they may.</summary>
    public static AssignmentDenial? CheckAssignee(TeamRole? role) =>
        role switch
        {
            null => AssignmentDenial.AssigneeNotInTeam,
            TeamRole.Guest => AssignmentDenial.AssigneeIsGuest,
            _ => null,
        };
}
