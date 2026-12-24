using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.WizardRounds;

[RemoteService]
public interface IWizardRoundService
{
    /// <summary>The Wizard rounds on a task itself, the first added first, each with how far everyone who has begun it is. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<WizardRoundSummary>> GetRoundsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     What a JSON file the caller may open is to the Decision Wizard, with the caller's own answers when it is a round. Refuses with
    ///     <see cref="Refusal.UnknownAttachment" />, for a file still being scanned too.
    /// </summary>
    Task<WizardFileView> GetFileAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the caller's answer to a question of a round in place of the one before; an empty one leaves the question open. Refuses with
    ///     <see cref="Refusal.UnknownAttachment" />, <see cref="Refusal.NotWizardRound" />, <see cref="Refusal.InvalidWizardAnswer" /> or
    ///     <see cref="Refusal.WizardAnswerTooLong" />.
    /// </summary>
    Task AnswerAsync(WizardAnswerForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Writes the caller's answers to a round, open questions too, as a file on its task in place of the one they finished before; the id of
    ///     that file. Refuses with <see cref="Refusal.UnknownAttachment" /> or <see cref="Refusal.NotWizardRound" />.
    /// </summary>
    Task<long> FinishAsync(long attachmentId, CancellationToken cancellationToken);
}
