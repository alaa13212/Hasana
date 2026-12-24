using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Rules;

/// <summary>What copying a Rule asks.</summary>
public sealed class DuplicateRuleForm
{
    public long RuleId { get; set; }

    /// <summary>What the copy is called.</summary>
    [ValidDisplayName(Refusal.MissingRuleName)]
    public string Name { get; set; } = string.Empty;
}
