namespace Hasana.Domain.Tasks;

/// <summary>Why <see cref="AssignmentRule" /> refuses an assignment.</summary>
public enum AssignmentDenial
{
    /// <summary>The assigner may not assign in this team: a Guest, someone outside it, or anyone but a lead or Dispatcher while it is lead-only.</summary>
    AssignerNotAllowed,

    /// <summary>The person to assign is a Guest of the team, and Guests are never assigned.</summary>
    AssigneeIsGuest,

    /// <summary>The person to assign does not belong to the team.</summary>
    AssigneeNotInTeam,
}
