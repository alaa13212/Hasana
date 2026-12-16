namespace Hasana.Domain.GitHub;

/// <summary>What GitHub decides about a pull request by its branch rules.</summary>
public enum ReviewDecision
{
    Approved,
    ChangesRequested,
    ReviewRequired,
}
