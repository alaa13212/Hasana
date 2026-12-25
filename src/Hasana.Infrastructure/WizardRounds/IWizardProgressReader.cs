using Hasana.Application.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Reads how far people are with the Wizard rounds of a task.</summary>
internal interface IWizardProgressReader
{
    /// <summary>
    ///     How far each person is with the rounds with <paramref name="roundIds" /> on the task with <paramref name="taskId" />, by round: those asked, by name, then
    ///     everyone else who has begun, the first to begin first.
    /// </summary>
    Task<ILookup<long, WizardProgress>> ReadAsync(long taskId, long[] roundIds, CancellationToken cancellationToken);
}
