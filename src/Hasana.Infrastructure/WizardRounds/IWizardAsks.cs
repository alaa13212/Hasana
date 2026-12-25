using Hasana.Domain.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Asks those who have not finished a Wizard round again as it comes back to them, within the open change that holds its task.</summary>
internal interface IWizardAsks
{
    /// <summary>Asks everyone still to finish a round of the task with <paramref name="taskId" />, which reopens.</summary>
    Task RenewOnTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Asks everyone still to finish the round with <paramref name="roundId" />, whose file is restored.</summary>
    Task RenewAsync(long roundId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RenewAsync" /> for a round reopened by hand, telling them.</summary>
    Task AskAgainAsync(long roundId, CancellationToken cancellationToken);

    /// <summary>Asks <paramref name="answerer" />, whose answers file is taken off, and tells them; does nothing when nobody named them or the round is closed.</summary>
    Task AskAgainAsync(WizardAnswerer answerer, CancellationToken cancellationToken);
}
