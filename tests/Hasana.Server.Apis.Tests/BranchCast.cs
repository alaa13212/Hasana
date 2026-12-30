using Hasana.Application.Filtering;
using Hasana.Application.Rules;

namespace Hasana.Server.Apis.Tests;

/// <summary>Makes Branches for the tests of Rules.</summary>
internal static class BranchCast
{
    /// <summary>A Branch for the tasks with <paramref name="word" /> in their names.</summary>
    public static RuleBranchForm Named(string word, params RuleActionForm[] actions) =>
        When(new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [word] }, actions);

    /// <summary>A Branch for the tasks that pass <paramref name="condition" />.</summary>
    public static RuleBranchForm When(FilterCondition condition, params RuleActionForm[] actions) => new() { Conditions = Only(condition), Actions = [.. actions] };

    public static RuleBranchForm Otherwise(params RuleActionForm[] actions) => new() { IsOtherwise = true, Actions = [.. actions] };

    public static FilterGroup Only(FilterCondition condition) => new() { Conditions = [condition] };
}
