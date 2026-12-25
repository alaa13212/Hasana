namespace Hasana.Domain.Goals;

/// <summary>Whether an item connected to a goal counts towards the goal's progress, or what keeps it out.</summary>
public enum GoalItemCounting
{
    /// <summary>Nothing of its kind counts, or an import gave it no weight, which makes it related work.</summary>
    Related,

    Counted,

    /// <summary>A sub-goal without a measure.</summary>
    NoMeasure,

    /// <summary>A sub-goal with a measure of its own that nothing counts towards yet.</summary>
    NoProgress,

    /// <summary>A sub-goal that counts another unit than the goal adds up, or none.</summary>
    AnotherUnit,

    /// <summary>A sub-goal closed as Dropped, or a project last reported Dropped.</summary>
    Dropped,

    /// <summary>A Delivery project that has no Milestones.</summary>
    NoMilestones,
}
