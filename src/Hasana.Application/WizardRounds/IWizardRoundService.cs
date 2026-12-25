using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.WizardRounds;

[RemoteService]
public interface IWizardRoundService
{
    /// <summary>The Wizard rounds on a task itself, the first added first, each with how far everyone asked to answer it, or who has begun it, is. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<WizardRoundSummary>> GetRoundsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     What a JSON file the caller may open is to the Decision Wizard, with the caller's own answers when it is a round. Refuses with
    ///     <see cref="Refusal.UnknownAttachment" />, for a file still being scanned too.
    /// </summary>
    Task<WizardFileView> GetFileAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the caller's answer to a question of a round in place of the one before; an empty one leaves the question open. Refuses with
    ///     <see cref="Refusal.UnknownAttachment" />, <see cref="Refusal.NotWizardRound" />, <see cref="Refusal.InvalidWizardAnswer" />,
    ///     <see cref="Refusal.WizardAnswerTooLong" /> or <see cref="Refusal.WizardRoundClosed" />.
    /// </summary>
    Task AnswerAsync(WizardAnswerForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Writes the caller's answers to a round, open questions too, as a file on its task in place of the one they finished before; the id of that file. Refuses
    ///     with <see cref="Refusal.UnknownAttachment" />, <see cref="Refusal.NotWizardRound" /> or <see cref="Refusal.WizardRoundClosed" />.
    /// </summary>
    Task<long> FinishAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes who is asked to answer an open round; someone named who cannot read its task follows it from then on. Refuses as <see cref="CloseAsync" /> does, for
    ///     a round closed by hand too, or with <see cref="Refusal.TooManyPeopleAsked" />, <see cref="Refusal.UnknownPerson" /> or <see cref="Refusal.PersonDeactivated" />.
    /// </summary>
    Task ChangeAskedAsync(WizardAskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Closes a round, which then asks nobody and takes no answers; does nothing to one closed by hand before. Refuses with
    ///     <see cref="Refusal.UnknownAttachment" />, <see cref="Refusal.NotWizardRound" />, <see cref="Refusal.ProjectChangeNotAllowed" /> or,
    ///     when its task is closed, <see cref="Refusal.WizardRoundClosed" />.
    /// </summary>
    Task CloseAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>Opens again a round closed by hand, asking those who have not finished it; does nothing to an open one. Refuses as <see cref="CloseAsync" /> does.</summary>
    Task ReopenAsync(long attachmentId, CancellationToken cancellationToken);
}
