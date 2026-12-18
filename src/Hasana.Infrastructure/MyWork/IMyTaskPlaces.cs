using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Keeps where tasks stand in their assignees' Your move as they change, within the open change.</summary>
internal interface IMyTaskPlaces
{
    /// <summary>Puts <paramref name="task" /> at the top of its assignee's Your move, marked as back to them; nothing while it has no assignee.</summary>
    Task BringBackAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Takes the back mark off <paramref name="task" /> for its assignee.</summary>
    Task ForgetBackAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Saves the order a person keeps their Your move in, while their row is held.</summary>
    Task ArrangeAsync(Arrangement arrangement, CancellationToken cancellationToken);
}
