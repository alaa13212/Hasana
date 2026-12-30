using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a count of the open tasks a Rule would be about asks.</summary>
public sealed class RuleMatchForm : RuleHolderFormBase, IRuleTaskBounds
{
    /// <summary>The filter a task must pass; null for none.</summary>
    public FilterGroup? Conditions { get; set; }

    public bool CanRunOnSubtasks { get; set; }

    public bool CanBeSetOffByRules { get; set; }
}
