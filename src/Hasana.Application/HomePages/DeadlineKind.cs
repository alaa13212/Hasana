namespace Hasana.Application.HomePages;

/// <summary>What falls on a day the Upcoming deadlines Widget lists.</summary>
public enum DeadlineKind
{
    /// <summary>The Due date of a task that is no Milestone.</summary>
    Task,

    Milestone,

    /// <summary>The Target finish of a project.</summary>
    TargetFinish,

    /// <summary>The last day of a goal's Goal period.</summary>
    GoalPeriodEnd,

    /// <summary>The day a project's next Status update is due.</summary>
    ProjectStatusUpdate,

    /// <summary>The day a goal's next Status update is due.</summary>
    GoalStatusUpdate,
}
