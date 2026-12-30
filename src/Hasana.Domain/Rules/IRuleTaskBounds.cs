namespace Hasana.Domain.Rules;

/// <summary>What decides, before any condition, which tasks a <see cref="Rule" /> can be about.</summary>
public interface IRuleTaskBounds
{
    /// <summary>What the Rule belongs to.</summary>
    RuleHolder Holder { get; }

    /// <summary>Whether the Rule runs on subtasks too.</summary>
    bool CanRunOnSubtasks { get; }

    /// <summary>Whether changes made by other Rules start the Rule too.</summary>
    bool CanBeSetOffByRules { get; }
}
