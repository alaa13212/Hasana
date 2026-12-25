namespace Hasana.Application.WizardRounds;

/// <summary>What was read about a Wizard round beside its file: whether it is closed, whether the caller may change it, and how far <paramref name="People" /> are.</summary>
public readonly record struct WizardRoundReadout(bool IsClosed, bool CanChange, IReadOnlyList<WizardProgress> People);
