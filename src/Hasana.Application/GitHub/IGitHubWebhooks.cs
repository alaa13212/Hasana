namespace Hasana.Application.GitHub;

/// <summary>Takes what GitHub delivers; on the server only, never called over HTTP.</summary>
public interface IGitHubWebhooks
{
    /// <summary>Whether GitHub is connected and <paramref name="signature" /> has the form of a signature header GitHub sends.</summary>
    Task<bool> IsExpectedAsync(string signature, CancellationToken cancellationToken);

    /// <summary>The ids of the tracked pull requests the delivery is about; null for a delivery the app did not sign.</summary>
    Task<IReadOnlyList<long>?> FindTrackedAsync(GitHubDelivery delivery, CancellationToken cancellationToken);

    /// <summary>Reads again the tracked pull requests with <paramref name="pullRequestIds" />.</summary>
    Task RefreshAsync(IReadOnlyList<long> pullRequestIds, CancellationToken cancellationToken);
}

/// <summary>One webhook delivery: its event name, its signature header and its body.</summary>
public sealed record GitHubDelivery(string Event, string Signature, ReadOnlyMemory<byte> Body);
