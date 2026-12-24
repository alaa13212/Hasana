namespace Hasana.Infrastructure.Tasks;

/// <summary>Relates tasks to the tasks a save newly mentions on them.</summary>
internal interface IMentionRelating
{
    /// <summary>
    ///     Relates each of <paramref name="mentioning" /> to the tasks it mentions that the caller may read and link to it, leaving out those that may not be related, within an open
    ///     change holding the tasks and in the same queries however many there are.
    /// </summary>
    Task RelateMentionedTasksAsync(IReadOnlyCollection<MentioningTask> mentioning, CancellationToken cancellationToken);
}
