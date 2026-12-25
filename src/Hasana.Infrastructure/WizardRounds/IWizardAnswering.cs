using Hasana.Application.Refusals;
using Hasana.Application.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Saves several answers to a Wizard round at once.</summary>
internal interface IWizardAnswering
{
    /// <summary>
    ///     Saves the caller's answers to the round with <paramref name="attachmentId" /> as <see cref="IWizardRoundService.AnswerAsync" /> does, all or none. An
    ///     agent's are marked as its own, and refused with <see cref="Refusal.WizardAnswerNotOpen" /> where its person left nothing open, or with
    ///     <see cref="Refusal.WizardFollowUpAnswered" /> where the change would close a follow-up its person answered.
    /// </summary>
    Task AnswerAllAsync(long attachmentId, IReadOnlyList<WizardAnswerForm> forms, CancellationToken cancellationToken);
}
