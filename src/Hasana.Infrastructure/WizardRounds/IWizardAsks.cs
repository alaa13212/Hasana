using Hasana.Application.Refusals;
using Hasana.Domain.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Asks people to answer a Wizard round, and those who have not finished it again as it comes back to them, within the open change that holds its task.</summary>
internal interface IWizardAsks
{
    /// <summary>Refuses with <see cref="Refusal.UnknownPerson" /> or <see cref="Refusal.PersonDeactivated" /> unless each of <paramref name="personIds" /> is the id of an active person; needs no open change.</summary>
    Task RequireActiveAsync(long[] personIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Asks the people <paramref name="naming" /> names who are not asked yet, or who are but may no longer read the task, lets each read it, and tells them
    ///     once the round's file may be opened. Refuses with <see cref="Refusal.UnknownPerson" /> or <see cref="Refusal.PersonDeactivated" />.
    /// </summary>
    Task NameAsync(WizardNaming naming, CancellationToken cancellationToken);

    /// <summary>Tells those named for the open ones of the rounds with <paramref name="roundIds" />, whose files a malware scan has just let through, that they are asked, as if named now.</summary>
    Task TellNamedAsync(long[] roundIds, CancellationToken cancellationToken);

    /// <summary>Asks everyone still to finish a round of the task with <paramref name="taskId" />, which reopens, telling those who were not told yet.</summary>
    Task RenewOnTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Asks everyone still to finish the round with <paramref name="roundId" />, whose file is restored and saved, telling those who were not told yet once the round is open.</summary>
    Task RenewAsync(long roundId, CancellationToken cancellationToken);

    /// <summary>Tells those named for the open rounds of the tasks with <paramref name="taskIds" />, which are restored and saved, who were not told yet.</summary>
    Task TellRestoredAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>As <see cref="RenewAsync" /> for a round reopened by hand, telling them all.</summary>
    Task AskAgainAsync(long roundId, CancellationToken cancellationToken);

    /// <summary>Asks <paramref name="answerer" />, whose answers file is taken off, and tells them; does nothing when nobody named them or the round is closed.</summary>
    Task AskAgainAsync(WizardAnswerer answerer, CancellationToken cancellationToken);
}
