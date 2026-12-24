using Hasana.Domain.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>A stored file read for the Decision Wizard, with its text.</summary>
internal sealed record StoredWizardFile(WizardFile File, string Text)
{
    /// <summary>A file that cannot be read as text, or is over the limit.</summary>
    public static readonly StoredWizardFile UNREADABLE = new(WizardFile.NONE, string.Empty);
}
