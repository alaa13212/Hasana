namespace Hasana.Domain.WizardRounds;

/// <summary>Further evidence of a question, behind a button; the label is null for the usual words.</summary>
public sealed record WizardPopup(string? Label, IReadOnlyList<WizardEvidence> Evidence);
