namespace Hasana.Domain.Goals;

/// <summary>The way a goal is measured.</summary>
public enum GoalMeasureKind
{
    /// <summary>Not at all.</summary>
    None,

    /// <summary>By hand, as a percentage.</summary>
    Percentage,

    /// <summary>By hand, as a number with a typed unit.</summary>
    Number,

    /// <summary>As the average of its sub-goals' progress, by weight.</summary>
    SubgoalAverage,

    /// <summary>As the sum of its sub-goals that count the same unit.</summary>
    SubgoalSum,

    /// <summary>As the average share of Milestones reached in its Delivery projects, by weight.</summary>
    Milestones,
}
