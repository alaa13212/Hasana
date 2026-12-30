namespace Hasana.Domain.Rules;

/// <summary>What a <see cref="RuleRun" /> notes on an action that was done.</summary>
public enum RuleRunNote
{
    /// <summary>The comment was added without a mention: the task had none of those it mentions by what they are to the task.</summary>
    NobodyMentioned,
}
