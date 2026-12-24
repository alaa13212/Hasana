namespace Hasana.Domain.WizardRounds;

/// <summary>A row of a question that asks for one answer for each row.</summary>
public sealed record WizardLine(string Id, string Label)
{
    public string? Note { get; init; }

    /// <summary>The label of the option the asker recommends.</summary>
    public string? Recommended { get; init; }

    /// <summary>Why the asker recommends it.</summary>
    public string? Because { get; init; }
}
