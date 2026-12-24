namespace Hasana.Domain.WizardRounds;

/// <summary>An answer a question offers, named by its label, with a description when it has one.</summary>
public sealed record WizardOption(string Label, string? Text);
