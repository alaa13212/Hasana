using System.Buffers;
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

    /// <summary>The characters of the hash in a signature header.</summary>
    private static readonly SearchValues<char> HASH_CHARACTERS = SearchValues.Create("0123456789abcdef");

    public async Task<bool> IsExpectedAsync(string signature, CancellationToken cancellationToken) =>
        IsWellFormed(signature) && await db.GitHubConnections.AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<long>?> FindTrackedAsync(GitHubDelivery delivery, CancellationToken cancellationToken)
    {
        GitHubConnection? connection = await db.GitHubConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (connection is null || !IsSigned(delivery, secrets.Decrypt(connection.WebhookSecret, SecretPlace.GITHUB_WEBHOOK_SECRET)))
            return null;

        if (!TRACKED_EVENTS.Contains(delivery.Event) || AddressIn(delivery.Body) is not { } address)
            return [];

        List<PullRequest> tracked = await db.PullRequests.AsNoTracking()
            .Where(pull => pull.Owner == address.Owner && pull.Repository == address.Repository && pull.Number == address.Number)
            .ToListAsync(CancellationToken.None);
        return tracked.Where(pull => connection.Serves(pull.Url)).Select(pull => pull.Id).ToList();
    }

    public async Task RefreshAsync(IReadOnlyList<long> pullRequestIds, CancellationToken cancellationToken)
    {
        if (pullRequestIds.Count > 0)
            await pulls.RefreshAsync(pullRequestIds, cancellationToken);
    }

    private static bool IsWellFormed(string signature) =>
        signature.Length == SIGNATURE_PREFIX.Length + SHA256.HashSizeInBytes * 2 && signature.StartsWith(SIGNATURE_PREFIX, StringComparison.Ordinal)
                                                                                && !signature.AsSpan(SIGNATURE_PREFIX.Length).ContainsAnyExcept(HASH_CHARACTERS);

    private static bool IsSigned(GitHubDelivery delivery, string secret)
    {
        string expected = SIGNATURE_PREFIX + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), delivery.Body.Span));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(delivery.Signature));
    }

    private static PullRequestAddress? AddressIn(ReadOnlyMemory<byte> body)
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
