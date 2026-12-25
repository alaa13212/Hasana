namespace Hasana.Domain.Teams;

/// <summary>A team policy a lead changes, or the Rules of the team's Intake, as the team policy change list names it.</summary>
public enum TeamPolicy
{
    WhoAssignsInsideTeam,
    MembersMayClaim,
    Dispatchers,
    TriageTarget,
    ReviewTypes,
    FormRequirement,
    IntakeRules,
}
