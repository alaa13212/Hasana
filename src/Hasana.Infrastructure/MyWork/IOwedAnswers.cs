namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds the reviews and decisions a person owes.</summary>
internal interface IOwedAnswers
{
    /// <summary>Every verdict and decision waited for from the person with <paramref name="personId" />, on open tasks.</summary>
    Task<IReadOnlyList<OwedAnswer>> ReadAsync(long personId, CancellationToken cancellationToken);
}
