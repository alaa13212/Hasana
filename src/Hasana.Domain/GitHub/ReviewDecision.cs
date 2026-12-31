namespace Hasana.Domain.GitHub;

/// <summary>Whether a pull request is approved, has changes requested or waits for a review on GitHub.</summary>
public enum ReviewDecision
{
    Approved,
    ChangesRequested,
    ReviewRequired,
}
