namespace Hasana.Domain.Rules;

/// <summary>Which sections or statuses start a <see cref="Rule" />.</summary>
public enum RuleTriggerChoice
{
    /// <summary>Every one.</summary>
    Any,

    /// <summary>The one the Rule names.</summary>
    Chosen,

    /// <summary>Every status that completes a task, those of reviews included.</summary>
    AnyCompleted,
}
