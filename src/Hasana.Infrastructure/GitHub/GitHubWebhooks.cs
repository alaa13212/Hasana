using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasana.Application.GitHub;
using Hasana.Domain.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.GitHub;

internal sealed class GitHubWebhooks(HasanaDbContext db, IOrganisationSecrets secrets, IPullRequests pulls) : IGitHubWebhooks
{
    private const string SIGNATURE_PREFIX = "sha256=";

    /// <summary>The events the app asks GitHub to deliver.</summary>
    public static readonly string[] TRACKED_EVENTS = ["pull_request", "pull_request_review"];

    public async Task<bool> ReceiveAsync(GitHubDelivery delivery, CancellationToken cancellationToken)
    {
        GitHubConnection? connection = await db.GitHubConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (connection is null || !IsSigned(delivery, secrets.Decrypt(connection.WebhookSecret)))
            return false;

        if (!TRACKED_EVENTS.Contains(delivery.Event) || AddressIn(delivery.Body) is not { } address)
            return true;

        List<PullRequest> tracked = await db.PullRequests.AsNoTracking()
            .Where(pull => pull.Owner == address.Owner && pull.Repository == address.Repository && pull.Number == address.Number)
            .ToListAsync(CancellationToken.None);
        List<long> ids = tracked.Where(pull => connection.Serves(pull.Url)).Select(pull => pull.Id).ToList();
        if (ids.Count > 0)
            await pulls.RefreshAsync(ids, CancellationToken.None);

        return true;
    }

    private static bool IsSigned(GitHubDelivery delivery, string secret)
    {
        string expected = SIGNATURE_PREFIX + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), delivery.Body));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(delivery.Signature));
    }

    private static PullRequestAddress? AddressIn(byte[] body)
    {
        try
        {
            using JsonDocument payload = JsonDocument.Parse(body);
            JsonElement root = payload.RootElement;
            JsonElement repository = root.GetProperty("repository");
            return new PullRequestAddress(repository.GetProperty("owner").GetProperty("login").GetString()!.ToLowerInvariant(),
                repository.GetProperty("name").GetString()!.ToLowerInvariant(), root.GetProperty("pull_request").GetProperty("number").GetInt32());
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
