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

    /// <summary>A goal, project or portfolio was connected.</summary>
    ItemConnected,

    /// <summary>A goal, project or portfolio was disconnected.</summary>
    ItemDisconnected,

    /// <summary>The weight of a connected item changed, from and to.</summary>
    ItemReweighted,

    /// <summary>The way of measuring, the unit, the starting value or the target changed, from and to.</summary>
    MeasureChanged,

    /// <summary>The visibility changed, from and to.</summary>
    VisibilityChanged,

    /// <summary>A Status update was posted.</summary>
    StatusUpdatePosted,

    /// <summary>A Status update was deleted.</summary>
    StatusUpdateDeleted,

    /// <summary>The goal was closed with a result.</summary>
    Closed,

    /// <summary>The goal was opened again.</summary>
    Reopened,

    /// <summary>The goal was deleted.</summary>
    Deleted,

    /// <summary>The deleted goal was brought back.</summary>
    Restored,

    /// <summary>The Status cadence changed, from and to.</summary>
    StatusCadenceChanged,
}
