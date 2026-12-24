namespace Hasana.Domain.Goals;

/// <summary>What a Goal activity entry records.</summary>
public enum GoalActivityKind
{
    /// <summary>The goal was made.</summary>
    Made,

    /// <summary>The name changed, from and to.</summary>
    NameChanged,

    /// <summary>The description changed.</summary>
    DescriptionChanged,

    /// <summary>The Goal owner changed, from and to a person or nobody.</summary>
    OwnerChanged,

    /// <summary>The Goal period changed, from and to.</summary>
    PeriodChanged,
}
