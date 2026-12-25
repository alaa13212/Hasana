namespace Hasana.Domain.WizardRounds;

/// <summary>A row in an answers file; its answer is empty when it was left open.</summary>
public sealed record WizardReadLine(string Label, string Words, string Note)
{
    /// <summary>Whether the person's Agent gave the answer.</summary>
    public bool IsByAgent { get; init; }
}
