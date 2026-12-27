namespace Hasana.Application.Tasks;

/// <summary>What the reader may do to a task beside assigning it and changing its dates, as its row in a list tells it.</summary>
[Flags]
public enum TaskActs
{
    None = 0,

    /// <summary>Assign it to themselves, when it is not theirs already.</summary>
    TakeOn = 1,

    /// <summary>Hand it off to another team, once it is assigned to them.</summary>
    HandOff = 2,

    /// <summary>Make themselves a Follower.</summary>
    Follow = 4,

    /// <summary>Stop being a Follower.</summary>
    StopFollowing = 8,

    AddToProject = 16,

    /// <summary>Mark it as a Milestone, or take the mark off.</summary>
    MarkMilestone = 32,

    Duplicate = 64,

    SaveAsTemplate = 128,

    Delete = 256,

    /// <summary>Change it, its status and its subtasks.</summary>
    Change = 512,
}
