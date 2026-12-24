namespace Hasana.Infrastructure.Tasks;

/// <summary>Settles what the descriptions of new tasks mention.</summary>
internal interface INewTaskMentions
{
    /// <summary>
    ///     Follows, tells and relates whoever and whatever the description of each task among <paramref name="taskIds" /> mentions, as a step of the change that made the
    ///     tasks.
    /// </summary>
    Task SettleAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
