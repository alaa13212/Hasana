namespace Hasana.Domain.WizardRounds;

/// <summary>What a piece of evidence in a Wizard round is.</summary>
public enum WizardEvidenceKind
{
    Text,

    /// <summary>Words taken from a source.</summary>
    Quote,

    Note,

    Code,

    /// <summary>What is hard or impossible to undo once decided.</summary>
    Stake,

    Table,

    Picture,
}
