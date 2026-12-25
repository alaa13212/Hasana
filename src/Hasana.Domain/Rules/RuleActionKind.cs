namespace Hasana.Domain.Rules;

/// <summary>What a <see cref="RuleAction" /> does to the task that started its Rule.</summary>
public enum RuleActionKind
{
    /// <summary>Moves the task to a section of the Rule's project.</summary>
    MoveToSection,

    /// <summary>Sets the task's status.</summary>
    SetStatus,

    /// <summary>Assigns the task to a person, or sends it to a team's Intake.</summary>
    Assign,

    /// <summary>Adds a comment to the task.</summary>
    AddComment,

    /// <summary>Makes people follow the task.</summary>
    AddFollowers,
}
