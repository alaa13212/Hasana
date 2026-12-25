namespace Hasana.Domain.WizardRounds;

/// <summary>A match played in a bracket: two options, and the one of them picked.</summary>
/// <param name="Round">The round of the bracket it was in, counting from 1.</param>
public sealed record WizardMatch(int Round, string First, string Second, string Winner)
{
    /// <summary>The option that was not picked.</summary>
    public string Loser => Winner == First ? Second : First;
}
