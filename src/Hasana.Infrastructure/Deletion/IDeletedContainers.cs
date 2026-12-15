namespace Hasana.Infrastructure.Deletion;

/// <summary>Finds the deleted project, task or comment an item has to wait for.</summary>
internal interface IDeletedContainers
{
    /// <summary>Reads the deleted projects and tasks, and the tasks above <paramref name="taskIds" />.</summary>
    Task<DeletedContainerLookup> LoadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
