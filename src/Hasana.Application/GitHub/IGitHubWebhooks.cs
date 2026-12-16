namespace Hasana.Application.GitHub;

/// <summary>Takes what GitHub delivers; on the server only, never called over HTTP.</summary>
public interface IGitHubWebhooks
{
    /// <summary>Reads again the tracked pull request the delivery is about; false for a delivery the app did not sign.</summary>
    Task<bool> ReceiveAsync(GitHubDelivery delivery, CancellationToken cancellationToken);
}

/// <summary>One webhook delivery: its event name, its signature header and its body.</summary>
public sealed record GitHubDelivery(string Event, string Signature, byte[] Body);
