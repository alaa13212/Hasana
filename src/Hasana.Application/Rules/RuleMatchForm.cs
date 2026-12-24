using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>What a count of the open tasks a Rule would be about asks.</summary>
public sealed class RuleMatchForm
{
    public long ProjectId { get; set; }

    /// <summary>The filter a task must pass; null for none.</summary>
    public FilterGroup? Conditions { get; set; }

    public bool CanRunOnSubtasks { get; set; }
}
