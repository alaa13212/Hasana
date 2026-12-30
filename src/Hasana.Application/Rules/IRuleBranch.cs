namespace Hasana.Application.Rules;

/// <summary>A Branch of a Rule: the tasks that take it and what they get.</summary>
public interface IRuleBranch<out TAction, out TBranch> : IRuleSteps<TAction, TBranch>, IConditioned where TBranch : IRuleBranch<TAction, TBranch>
{
    /// <summary>Whether every task takes the Branch that no earlier one of its set matches.</summary>
    bool IsOtherwise { get; }
}
