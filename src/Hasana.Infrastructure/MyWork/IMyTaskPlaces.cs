using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Keeps where tasks stand on people's My Tasks as they change, within the open change.</summary>
internal interface IMyTaskPlaces
{
    /// <summary>Puts <paramref name="task" /> at the top of its assignee's group that holds it, marked as back to them, and answers the place it moved; nothing while it has no assignee.</summary>
    Task<MovedTaskPlace?> BringBackAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Takes the back mark off <paramref name="task" /> for its assignee, and answers the place that had it; null for none.</summary>
    Task<MovedTaskPlace?> ForgetBackAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts <paramref name="task" />, just reopened after being closed at <paramref name="closedAt" />, at the top of its assignee's group that held it, or of Recently
    ///     assigned once it had left their My Tasks, and answers the place it moved; null while it has no assignee.
    /// </summary>
    Task<MovedTaskPlace?> ReopenAsync(TaskItem task, DateTimeOffset closedAt, CancellationToken cancellationToken);

    /// <summary>Lets the task with <paramref name="taskId" /> keep the sections it was in for whoever an undone change gives it back to.</summary>
    Task KeepSectionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Puts the places <paramref name="moved" /> names back as they stood, apart from those their person moved since.</summary>
    Task PutBackAsync(IReadOnlyList<MovedTaskPlace> moved, CancellationToken cancellationToken);

    /// <summary>Saves the order a person keeps the tasks that are their move in, while their row is held.</summary>
    Task ArrangeAsync(Arrangement arrangement, CancellationToken cancellationToken);
}
