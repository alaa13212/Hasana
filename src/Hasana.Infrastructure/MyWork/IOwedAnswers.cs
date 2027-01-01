namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds the reviews, decisions and answers to Wizard rounds a person owes, and the stalled ones a lead has to ask somebody else for.</summary>
internal interface IOwedAnswers
{
    /// <summary>
    ///     A query of every verdict, decision and finished set of answers waited for on open tasks from the person with <paramref name="personId" />, those of
    ///     the unrouted teams they route and what they have to ask somebody else for as a lead among them; a task may have several.
    /// </summary>
    Task<IQueryable<OwedAnswer>> QueryAsync(long personId, CancellationToken cancellationToken);

    /// <summary>As <see cref="QueryAsync" />, with the answers to Wizard rounds on tasks the person may not read any more among them, for a caller who asks which of the tasks they may read.</summary>
    Task<IQueryable<OwedAnswer>> QueryAskedAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Every verdict, decision and finished set of answers waited for on the open tasks among <paramref name="taskIds" />, and on those with one that a team among
    ///     <paramref name="teamIds" /> waits to route, with what leads have to ask somebody else for on those and on the tasks of the teams.
    /// </summary>
    Task<IReadOnlyList<WaitingAnswer>> ReadWaitingAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Every verdict, decision and finished set of answers waited for on the open tasks among <paramref name="taskIds" />, and what leads have to ask somebody else for there, with the people who owe them.</summary>
    Task<WaitingAnswers> ReadOwedAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The ids among <paramref name="taskIds" /> on which the person with <paramref name="personId" /> owes a verdict, those of the unrouted teams they route among them, a decision or the answers to a Wizard round.</summary>
    Task<IReadOnlySet<long>> FindOwedTaskIdsAsync(long personId, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
