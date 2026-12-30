using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Application.Extensions;

/// <summary>Reads what a Rule or one of its Branches does through all levels.</summary>
public static class RuleStepsExtensions
{
    /// <summary>The actions of <paramref name="steps" /> and of the Branches in it, at any depth, read from the top.</summary>
    public static IEnumerable<TAction> ActionsInside<TAction, TBranch>(this IRuleSteps<TAction, TBranch> steps) where TBranch : IRuleBranch<TAction, TBranch> =>
        steps.Actions.Concat(steps.Branches.SelectMany(branch => branch.ActionsInside()));

    /// <summary>The Branches in <paramref name="steps" />, at any depth, read from the top.</summary>
    public static IEnumerable<TBranch> BranchesInside<TAction, TBranch>(this IRuleSteps<TAction, TBranch> steps) where TBranch : IRuleBranch<TAction, TBranch> =>
        steps.Branches.SelectMany(branch => branch.BranchesInside().Prepend(branch));

    /// <summary>How many levels of Branches there are in <paramref name="steps" />; 0 for none.</summary>
    public static int LevelsInside<TAction, TBranch>(this IRuleSteps<TAction, TBranch> steps) where TBranch : IRuleBranch<TAction, TBranch> =>
        steps.Branches.Select(branch => branch.LevelsInside() + 1).DefaultIfEmpty(0).Max();

    /// <summary>Whether <paramref name="saved" /> does what <paramref name="steps" /> say already, its Branches asking the same too.</summary>
    public static bool IsDoingAs(this IRuleSteps<RuleActionForm, RuleBranchForm> steps, IRuleSteps<RuleEffect, RuleBranchView> saved) =>
        steps.Actions.Select(action => action.ToEffect()).SequenceEqual(saved.Actions.Select(effect => (RuleEffect?)effect))
        && steps.Branches.Count == saved.Branches.Count && steps.Branches.Zip(saved.Branches).All(pair => pair.First.IsAsSaved(pair.Second));

    /// <summary>What kind of Branch the one at <paramref name="index" /> of its set is, counting from 0.</summary>
    public static RuleBranchKind KindAt(int index, bool isOtherwise) => isOtherwise ? RuleBranchKind.Otherwise : index == 0 ? RuleBranchKind.If : RuleBranchKind.OtherwiseIf;
}
