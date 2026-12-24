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
}
