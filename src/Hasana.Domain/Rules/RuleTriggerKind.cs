namespace Hasana.Domain.Rules;

/// <summary>What happens to a task that starts a <see cref="Rule" />.</summary>
public enum RuleTriggerKind
{
    /// <summary>The task is added to the project.</summary>
    AddedToProject,

    /// <summary>The task moves to a section of the project.</summary>
    MovedToSection,

    /// <summary>The task gets a status.</summary>
    StatusSet,

    /// <summary>The task is assigned to a person.</summary>
    AssignedToPerson,

    /// <summary>The task is assigned to a team other than the one it had.</summary>
    AssignedToTeam,

    /// <summary>The task lands in a team's Intake.</summary>
    LandedInIntake,

    /// <summary>The value of a Custom field is set, changed or cleared.</summary>
    FieldChanged,

    /// <summary>The task gets a Tag.</summary>
    TagAdded,

    /// <summary>The task loses a Tag.</summary>
    TagRemoved,

    /// <summary>A date of the task is set, changed or cleared.</summary>
    DateChanged,

    /// <summary>A day counted from a date of the task comes.</summary>
    DateComing,

    /// <summary>The task is made by a Form, or a Form is filled in on it.</summary>
    FormFilledIn,

    /// <summary>The task waited in the Intake past its team's Triage target.</summary>
    TriageTargetPassed,

    /// <summary>The task is newly assigned to the Rule's person, or a review, decision or Wizard round on it newly asked of them.</summary>
    NewlyMine,

    /// <summary>The task comes back to the Rule's person, no longer waiting on others.</summary>
    BackToMe,

    /// <summary>The last of the task's Expected deliverables that was missing no longer is, and at least one is delivered.</summary>
    ExpectedDelivered,
}
