using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Reads stored files for the Decision Wizard, keeping those read last.</summary>
internal interface IWizardFiles
{
    /// <summary>What <paramref name="attachment" />, a stored file, is to the wizard; throws when the storage fails or does not answer in time.</summary>
    Task<StoredWizardFile> ReadAsync(Attachment attachment, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" /> for a page that goes on without the file; null, and logged, when the storage is slow or fails, or did a moment ago.</summary>
    Task<StoredWizardFile?> FindAsync(Attachment attachment, CancellationToken cancellationToken);
}
