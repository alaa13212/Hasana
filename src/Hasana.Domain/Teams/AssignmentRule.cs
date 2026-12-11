namespace Hasana.Domain.Teams;

/// <summary>The one rule for assigning a person to a team's task, which every way of assigning goes through.</summary>
public static class AssignmentRule
{
    /// <summary>
    ///     Why the assigner may not assign the person, or null when they may. Leads and Dispatchers assign, members
    ///     too unless the team is lead-only, Guests never; the person assigned holds a role other than Guest.
    /// </summary>
    public static AssignmentDenial? Check(AssignmentAttempt attempt)
    {
        if (!MayAssign(attempt))
            return AssignmentDenial.AssignerNotAllowed;

        return attempt.AssigneeRole switch
        {
            null => AssignmentDenial.AssigneeNotInTeam,
            TeamRole.Guest => AssignmentDenial.AssigneeIsGuest,
            _ => null,
        };
    }

    private static bool MayAssign(AssignmentAttempt attempt)
    {
        if (attempt.Assigner.Role == TeamRole.Guest)
            return false;

        return attempt.Assigner.Has(TeamRight.Dispatch) || (!attempt.IsLeadOnly && attempt.Assigner.Role == TeamRole.Member);
    }
}
