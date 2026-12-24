using Hasana.Application.Validation;

namespace Hasana.Application.Goals;

/// <summary>What setting a goal's current value asks.</summary>
public sealed class GoalValueForm
{
    public long GoalId { get; set; }

    /// <summary>The number of the progress line the caller saw.</summary>
    public int Line { get; set; }

    [GoalNumber]
    public decimal? Number { get; set; }
}
