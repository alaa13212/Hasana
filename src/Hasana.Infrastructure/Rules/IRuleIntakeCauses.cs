namespace Hasana.Infrastructure.Rules;

/// <summary>Knows which Rules led tasks to the Intakes they landed in.</summary>
internal interface IRuleIntakeCauses
{
    /// <summary>Keeps that the Rules with <paramref name="ruleIds" /> and no others led to each of <paramref name="landings" />, and saves it.</summary>
    Task KeepAsync(IReadOnlyCollection<IntakePlace> landings, long[] ruleIds, CancellationToken cancellationToken);

    /// <summary>The ids of the Rules that led each of the tasks with <paramref name="taskIds" /> to the Intakes it landed in.</summary>
    Task<ILookup<IntakePlace, long>> ReadAsync(long[] taskIds, CancellationToken cancellationToken);
}
