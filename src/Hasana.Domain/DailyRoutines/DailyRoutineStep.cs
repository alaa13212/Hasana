namespace Hasana.Domain.DailyRoutines;

/// <summary>A step of the Daily routine, in the order people go through them.</summary>
public enum DailyRoutineStep
{
    /// <summary>Nothing in the person's Inbox is new.</summary>
    Inbox,

    /// <summary>No open task of theirs is late.</summary>
    LateTasks,

    /// <summary>No verdict or decision waits for them.</summary>
    Answers,

    /// <summary>An open task of theirs is due today or later, or its Due date is paused.</summary>
    PlannedWork,

    /// <summary>The person saved Today's update.</summary>
    TodaysUpdate,
}
