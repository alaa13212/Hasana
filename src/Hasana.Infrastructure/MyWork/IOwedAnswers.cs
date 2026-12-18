namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds the reviews and decisions a person owes.</summary>
internal interface IOwedAnswers
{
    /// <summary>Every verdict and decision waited for from the people with <paramref name="personIds" />, on open tasks.</summary>
    Task<IReadOnlyList<OwedAnswer>> ReadAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken);
}
