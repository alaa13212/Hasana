namespace Hasana.Infrastructure.Tasks;

/// <summary>Puts tags on tasks and takes one off, with their histories, within the open change and in the same queries however many tags and tasks there are.</summary>
internal interface ITaskTagging
{
    /// <summary>Puts each of the tags on those of the tasks that lack it, which the caller has checked can take it.</summary>
    Task PutOnAsync(IReadOnlyCollection<long> tagIds, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>Takes the tag off those of the tasks that have it, which the caller has checked it can be taken off.</summary>
    Task TakeOffAsync(long tagId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
