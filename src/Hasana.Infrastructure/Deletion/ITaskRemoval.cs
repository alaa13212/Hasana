namespace Hasana.Infrastructure.Deletion;

/// <summary>Removes tasks from the database and releases the files of their attachments.</summary>
internal interface ITaskRemoval
{
    /// <summary>Deletes the tasks, deepest first, and queues the release of their attachments' files, within an open change holding them.</summary>
    Task RemoveAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>Queues the release of the files stored under <paramref name="keys" />.</summary>
    Task ReleaseAsync(string[] keys, CancellationToken cancellationToken);
}
