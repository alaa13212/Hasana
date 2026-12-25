using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Keeps a person's saved answers in step with their answers file, read with its <see cref="Attachment.Answers" />, as it is taken off and restored; the file's task is held.</summary>
internal interface IWizardAnswerKeeper
{
    /// <summary>
    ///     Takes off <paramref name="file" />, an answers file, clears the answers of whoever finished it and asks them again if someone named them; refuses with
    ///     <see cref="Refusal.WizardAnswersRemovalNotAllowed" /> for anyone but them and workspace admins.
    /// </summary>
    Task TakeOffAsync(Attachment file, CancellationToken cancellationToken);

    /// <summary>Restores <paramref name="file" />, an answers file, with the answers it holds, in place of those saved and finished since.</summary>
    Task RestoreAsync(Attachment file, CancellationToken cancellationToken);
}
