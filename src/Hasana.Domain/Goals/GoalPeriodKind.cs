namespace Hasana.Domain.Goals;

/// <summary>How long a Goal period is.</summary>
public enum GoalPeriodKind
{
    /// <summary>A whole goal year.</summary>
    Year,

    /// <summary>One of the two halves of a goal year.</summary>
    Half,

    /// <summary>One of the four quarters of a goal year.</summary>
    Quarter,

    /// <summary>Its own first and last day, in no goal year.</summary>
    Custom,
}
