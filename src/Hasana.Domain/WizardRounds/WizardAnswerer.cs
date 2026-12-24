namespace Hasana.Domain.WizardRounds;

/// <summary>The person with <paramref name="PersonId" /> as someone answering the round in the attachment with <paramref name="RoundId" />.</summary>
public readonly record struct WizardAnswerer(long RoundId, long PersonId);
