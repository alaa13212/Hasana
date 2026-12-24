using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Reads stored files for the Decision Wizard, keeping those read last.</summary>
internal interface IWizardFiles
{
    /// <summary>What <paramref name="attachment" />, a stored file, is to the wizard; throws when the storage fails or does not answer in time.</summary>
    Task<StoredWizardFile> ReadAsync(Attachment attachment, CancellationToken cancellationToken);
}
