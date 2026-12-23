namespace Hasana.Infrastructure.Shifting;

/// <summary>How a task's dates come to move.</summary>
internal enum DueDateMoveKind
{
    /// <summary>A change of the dates themselves: a later Due date is a push, and the task's assignee is told of any conflict it leaves the task in.</summary>
    ByHand,

    /// <summary>A Due date given while assigning a task outside Intake: as <see cref="ByHand" />, but conflicts are told only when the dates move later.</summary>
    Assigning,

    /// <summary>The Due date a team commits to when it accepts the task from Intake: never a push, and conflicts are told as for <see cref="Assigning" />.</summary>
    Accepting,
}
