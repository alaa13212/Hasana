using Hasana.Application.Selections;

namespace Hasana.Infrastructure.Selections;

/// <summary>Reads the tasks of a Selection, in the same queries however many there are.</summary>
internal interface ISelectionReader
{
    /// <summary>The tasks with <paramref name="taskIds" /> as they stand for the caller.</summary>
    Task<SelectedTasks> ReadAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>How the reviews and Decision requests of the tasks the caller may read stand.</summary>
    Task<SelectedReviews> ReadReviewsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The tags the tasks have and can take.</summary>
    Task<SelectedTags> ReadTagsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The names and paths of the tasks the caller may read, in their order.</summary>
    Task<IReadOnlyList<SelectedTaskLink>> ReadLinksAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>What deleting the tasks takes with it.</summary>
    Task<SelectedRemoval> ReadRemovalAsync(SelectedTasks tasks, CancellationToken cancellationToken);
}
