namespace Hasana.Application.Rules;

/// <summary>What a Rule does, or one of its Branches: actions in order, then perhaps a set of Branches of which the first that matches runs.</summary>
public interface IRuleSteps<out TAction, out TBranch> where TBranch : IRuleBranch<TAction, TBranch>
{
    IReadOnlyList<TAction> Actions { get; }

    IReadOnlyList<TBranch> Branches { get; }
}
