namespace Hasana.Domain.Rules;

/// <summary>The people an action of a <see cref="Rule" /> reaches by what they are to the task when it runs.</summary>
[Flags]
public enum RuleRoles
{
    None = 0,

    /// <summary>The person the task is assigned to.</summary>
    Assignee = 1,

    /// <summary>The task's Requester.</summary>
    Requester = 2,

    /// <summary>The person whose change set the Rule off, directly or through other Rules.</summary>
    SetOffBy = 4,
}
