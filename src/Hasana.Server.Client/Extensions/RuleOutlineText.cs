using Hasana.Application.Extensions;
using Hasana.Application.Rules;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the Branches of a Rule are called, what they hold and whether they miss something.</summary>
public static class RuleOutlineText
{
    /// <summary>What tells the Branch from every other of its Rule, such as "Otherwise if 2.1".</summary>
    public static string BranchName<TAction, TBranch>(this IStringLocalizer<Strings> localizer, RuleOutline<TAction, TBranch> branch) where TBranch : class, IRuleBranch<TAction, TBranch> =>
        localizer["RuleBranchNumbered", localizer.Name(branch.Kind), branch.Path.Isolated()];

    /// <summary>What tells the action at <paramref name="index" /> of <paramref name="part" />, counting from 0, from every other of the Rule, such as "Then 2 (If 1)".</summary>
    public static string ActionName<TAction, TBranch>(this IStringLocalizer<Strings> localizer, RuleOutline<TAction, TBranch> part, int index) where TBranch : class, IRuleBranch<TAction, TBranch>
    {
        string order = localizer.OrderOf(index, part.Steps.Actions.Count);
        return part.Branch is null ? order : localizer["RuleStepWithin", order.Isolated(), localizer.BranchName(part).Isolated()];
    }

    /// <summary>How many actions and Branches there are in <paramref name="steps" />.</summary>
    public static string ContentsOf<TAction, TBranch>(this IStringLocalizer<Strings> localizer, IRuleSteps<TAction, TBranch> steps) where TBranch : IRuleBranch<TAction, TBranch>
    {
        (int actions, int branches) = (steps.ActionsInside().Count(), steps.BranchesInside().Count());
        string does = localizer["RuleBranchActions".PluralKey(actions), actions];
        return branches == 0 ? does : localizer["RuleListed", does.Isolated(), localizer["RuleBranchBranches".PluralKey(branches), branches].Value];
    }

    /// <summary>Whether a condition of a Rule of <paramref name="holder" /> names something that is gone.</summary>
    public static bool HasGone(this IConditioned part, RuleHolder holder) => part.Conditions?.AllConditions().Any(condition => RuleFilter.IsGone(condition, holder)) == true;
}
