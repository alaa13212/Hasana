namespace Hasana.Application.HomePages;

/// <summary>What the Recent activity Widget tells of.</summary>
public enum RecentActivityKind
{
    TaskCompleted,

    MilestoneReached,

    /// <summary>A Milestone given another date.</summary>
    MilestoneMoved,

    /// <summary>A project's Status update posted.</summary>
    StatusUpdatePosted,

    ProjectCreated,

    ProjectCompleted,

    ProjectReopened,

    /// <summary>A project given another Target finish.</summary>
    TargetFinishMoved,

    GoalCreated,

    /// <summary>An open goal's Status update posted.</summary>
    GoalUpdated,

    GoalClosed,
}
