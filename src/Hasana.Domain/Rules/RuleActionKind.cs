namespace Hasana.Domain.Rules;

/// <summary>What a <see cref="RuleAction" /> does to the task that started its Rule.</summary>
public enum RuleActionKind
{
    /// <summary>Moves the task to a section of the Rule's project.</summary>
    MoveToSection,

    /// <summary>Sets the task's status.</summary>
    SetStatus,
}
