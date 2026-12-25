namespace Hasana.Domain.Rules;

/// <summary>Which of the things a <see cref="RuleTriggerKind" /> covers start a <see cref="Rule" />.</summary>
public enum RuleTriggerChoice
{
    /// <summary>Every one.</summary>
    Any,

    /// <summary>The one the Rule names.</summary>
    Chosen,

    /// <summary>Every status that completes a task, those of reviews included.</summary>
    AnyCompleted,

    /// <summary>A value given where there was none.</summary>
    Set,

    /// <summary>A value replaced by another.</summary>
    Changed,

    /// <summary>A value taken away.</summary>
    Cleared,

    /// <summary>An assignment to the team, or anything else no other way of landing in an Intake covers.</summary>
    Assigned,

    /// <summary>A Form that was sent.</summary>
    ByForm,

    /// <summary>A Forward from another Intake.</summary>
    Forwarded,

    /// <summary>A Hand-off from another team.</summary>
    HandedOff,

    /// <summary>A return, by its assignee or on an approval.</summary>
    Returned,
}
