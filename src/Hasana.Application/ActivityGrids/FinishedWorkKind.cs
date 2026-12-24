namespace Hasana.Application.ActivityGrids;

/// <summary>A kind of finished work an Activity grid counts.</summary>
public enum FinishedWorkKind
{
    /// <summary>A task or subtask was closed, any way.</summary>
    TaskClosed,

    /// <summary>A Milestone was reached.</summary>
    MilestoneReached,

    /// <summary>A Status update was posted.</summary>
    StatusUpdatePosted,

    /// <summary>A project was completed.</summary>
    ProjectCompleted,

    /// <summary>A completed project was reopened.</summary>
    ProjectReopened,
}
