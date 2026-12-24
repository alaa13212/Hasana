namespace Hasana.Infrastructure.Tasks;

/// <summary>Puts a tag on tasks and takes it off, with their histories, within the open change and in the same queries however many tasks there are.</summary>
internal interface ITaskTagging
{
    /// <summary>Puts the tag on those of the tasks that lack it, which the caller has checked can take it.</summary>
    Task PutOnAsync(long tagId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Takes the tag off those of the tasks that have it, which the caller has checked it can be taken off.</summary>
    Task TakeOffAsync(long tagId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
