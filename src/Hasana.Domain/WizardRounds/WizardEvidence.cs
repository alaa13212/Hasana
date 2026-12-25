namespace Hasana.Domain.WizardRounds;

/// <summary>A piece of evidence of a question, or of one of its popups.</summary>
/// <param name="Text">What it says; for a table its title and for a picture what it shows, empty when the file does not say.</param>
public sealed record WizardEvidence(WizardEvidenceKind Kind, string Text)
{
    /// <summary>Where a quote or code is from.</summary>
    public string? Source { get; init; }

    /// <summary>The picture itself, as the address of data that holds all of it; null when it is on a website.</summary>
    public string? Picture { get; init; }

    /// <summary>The http or https address of a picture on a website.</summary>
    public string? Address { get; init; }

    /// <summary>The heads of a table's columns.</summary>
    public IReadOnlyList<string> Columns { get; init; } = [];

    /// <summary>The rows of a table, each with a cell for every column.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; init; } = [];

    /// <summary>The piece without the data of a picture that its file holds.</summary>
    public WizardEvidence WithoutPictureData() => Picture is null ? this : this with { Picture = null };
}
