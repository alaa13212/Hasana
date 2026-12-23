namespace Hasana.Infrastructure.Shifting;

/// <summary>How a task's dates come to move.</summary>
internal enum DueDateMoveKind
{
    /// <summary>A change of the dates themselves: a later Due date is a push, and the task's assignee is told of any conflict it leaves the task in.</summary>
    ByHand,

    /// <summary>The Due date a team commits to when it accepts the task from Intake: as <see cref="ByHand" />, but never a push.</summary>
    Accepting,
}
