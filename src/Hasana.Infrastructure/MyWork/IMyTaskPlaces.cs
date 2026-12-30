using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Keeps where tasks stand on people's My Tasks as they change, within the open change.</summary>
internal interface IMyTaskPlaces
{
    /// <summary>Puts <paramref name="task" /> at the top of its assignee's group that holds it, marked as back to them, and answers the place it moved; nothing while it has no assignee.</summary>
    Task<MovedTaskPlace?> BringBackAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Takes the back mark off each of <paramref name="tasks" /> for its assignee, in the same queries however many there are, and answers the places that had it.</summary>
    Task<IReadOnlyList<MovedTaskPlace>> ForgetBackAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts <paramref name="task" />, just reopened after being closed at <paramref name="closedAt" />, at the top of its assignee's group that held it, or of Recently
    ///     assigned once it had left their My Tasks, and answers the place it moved; null while it has no assignee.
    /// </summary>
    Task<MovedTaskPlace?> ReopenAsync(TaskItem task, DateTimeOffset closedAt, CancellationToken cancellationToken);

    /// <summary>Puts the task of <paramref name="undone" /> back in the sections that change took it out of.</summary>
    Task GiveSectionsBackAsync(UndoableChangeBase undone, CancellationToken cancellationToken);

    /// <summary>Puts the tasks with <paramref name="taskIds" />, each with an answer newly asked of the person or a stalled ask newly left to them, at the top of the groups that hold them, in that order, while their row is held.</summary>
    Task PutAskedOnTopAsync(long personId, IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Puts the places <paramref name="moved" /> names back as they stood, apart from those their person moved since.</summary>
    Task PutBackAsync(IReadOnlyList<MovedTaskPlace> moved, CancellationToken cancellationToken);

    /// <summary>Saves the order a person keeps the tasks of their My Tasks in, while their row is held.</summary>
    Task ArrangeAsync(Arrangement arrangement, CancellationToken cancellationToken);

    /// <summary>Puts the task of <paramref name="wanted" /> in the section it names, or in Recently assigned for none, giving it a place when it has none.</summary>
    Task PutInAsync(MyTaskPlace wanted, CancellationToken cancellationToken);
}
