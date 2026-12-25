namespace Hasana.Domain.WizardRounds;

/// <summary>Further evidence of a question, behind a button; the label is null for the usual words.</summary>
public sealed record WizardPopup(string? Label, IReadOnlyList<WizardEvidence> Evidence)
{
    /// <summary>The popup without the data of the pictures that its file holds.</summary>
    public WizardPopup WithoutPictureData() => this with { Evidence = Evidence.Select(piece => piece.WithoutPictureData()).ToList() };
}
