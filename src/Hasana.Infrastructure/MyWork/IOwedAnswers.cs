namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds the reviews and decisions a person owes.</summary>
internal interface IOwedAnswers
{
    /// <summary>
    ///     A query of every verdict and decision waited for on open tasks from the person with <paramref name="personId" />, those of
    ///     the unrouted teams they route among them; a task may have several.
    /// </summary>
    Task<IQueryable<OwedAnswer>> QueryAsync(long personId, CancellationToken cancellationToken);
}
