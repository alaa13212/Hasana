namespace Hasana.Domain.WizardRounds;

/// <summary>A link of a question; the address is null when it is not an http or https one, and the link then opens nothing.</summary>
public sealed record WizardLink(string Label, string? Address);
