using Hasana.Domain.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>A stored file read for the Decision Wizard, with its text.</summary>
internal sealed record StoredWizardFile(WizardFile File, string Text)
{
    /// <summary>A file that cannot be read as text, or is over the limit with nothing of the wizard's about it.</summary>
    public static readonly StoredWizardFile UNREADABLE = new(WizardFile.NONE, string.Empty);

    /// <summary>A file over the limit that may be a round.</summary>
    public static readonly StoredWizardFile TOO_LARGE = new(new WizardFile(Problem: new WizardProblem(WizardProblemKind.TooLarge)), string.Empty);
}
