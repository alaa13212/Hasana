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
}
