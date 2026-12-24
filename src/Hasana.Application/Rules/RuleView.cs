using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule with what starts it and what it does, in order.</summary>
public sealed record RuleView(long Id, string Name, bool IsOn, RuleTrigger Trigger, IReadOnlyList<RuleEffect> Actions)
{
    /// <summary>The view of <paramref name="rule" />, read with its actions.</summary>
    public static RuleView From(Rule rule) =>
        new(rule.Id, rule.Name, rule.IsOn, rule.Trigger, rule.Actions.OrderBy(action => action.Position).Select(action => action.Effect).ToList());
}
