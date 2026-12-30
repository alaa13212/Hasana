using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.GitHub;

internal sealed class GitHubClient(IHttpClientFactory clients, TimeProvider clock, ILogger<GitHubClient> logger) : IGitHubClient
{
    public const string HTTP_CLIENT_NAME = "GitHub";

    /// <summary>How many pull requests one query reads.</summary>
    public const int PULL_REQUESTS_PER_QUERY = 20;

    private const string USER_AGENT = "Hasana";
    private const string MEDIA_TYPE = "application/vnd.github+json";

    private const string PULL_REQUEST_FIELD = "pullRequest";
    private const string DECISION_FIELD = "reviewDecision";

    private const string PULL_REQUEST_FIELDS = $$"""
        title state isDraft createdAt mergedAt closedAt additions deletions changedFiles headRefName baseRefName {{DECISION_FIELD}}
        author { login }
        latestOpinionatedReviews(first: 100, writersOnly: true) { nodes { id state submittedAt author { __typename login } } }
        reviewRequests(first: 100) { nodes { requestedReviewer { __typename ... on User { login } ... on Bot { login } ... on Mannequin { login } ... on Team { name } } } }
        """;

    /// <summary>How long GitHub may take to answer one call; it ends its own queries after 10 seconds.</summary>
    public static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan JWT_CLOCK_DRIFT = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan JWT_LIFETIME = TimeSpan.FromMinutes(9);

    public async Task<GitHubAppKeys> ConvertManifestAsync(string serverAddress, string code, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = new(HttpMethod.Post, $"{RestOf(serverAddress)}/app-manifests/{Uri.EscapeDataString(code)}/conversions");
        using JsonDocument answer = await SendAsync(request, cancellationToken) ?? throw Refused("GitHub does not know the manifest code.");
        JsonElement app = answer.RootElement;
        return new GitHubAppKeys(app.GetProperty("id").GetInt64(), app.GetProperty("slug").GetString()!, app.GetProperty("pem").GetString()!, app.GetProperty("webhook_secret").GetString()!);
    }

    public async Task<string> ReadSlugAsync(GitHubCredentials credentials, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = AsApp(new AppCall(HttpMethod.Get, $"{RestOf(credentials.ServerAddress)}/app"), credentials);
        using JsonDocument answer = await SendAsync(request, cancellationToken) ?? throw Refused("GitHub has no such app.");
        return answer.RootElement.GetProperty("slug").GetString()!;
    }

    public async Task<IReadOnlyDictionary<PullRequestAddress, PullRequestRead>> ReadAsync(GitHubCredentials credentials, IReadOnlyCollection<PullRequestAddress> addresses, CancellationToken cancellationToken)
    {
        Dictionary<PullRequestAddress, PullRequestRead> reads = new();
        Dictionary<long, List<PullRequestAddress>> installed = new();
        foreach (IGrouping<(string Owner, string Repository), PullRequestAddress> repository in addresses.Distinct().GroupBy(address => (address.Owner, address.Repository)))
        {
            try
            {
                HttpRequestMessage request = AsApp(new AppCall(HttpMethod.Get, $"{RestOf(credentials.ServerAddress)}/repos/{repository.Key.Owner}/{repository.Key.Repository}/installation"), credentials);
                using JsonDocument? installation = await SendAsync(request, cancellationToken);
                if (installation is null)
                {
                    logger.LogInformation("The GitHub App is not installed on {Owner}/{Repository}, so its pull requests cannot be read.", repository.Key.Owner, repository.Key.Repository);
                    Fill(reads, new Failure(repository, Refusal.UnknownPullRequest));
                    continue;
                }

                long id = installation.RootElement.GetProperty("id").GetInt64();
                installed.TryAdd(id, new List<PullRequestAddress>());
                installed[id].AddRange(repository);
            }
            catch (GitHubException exception)
            {
                logger.LogWarning(exception, "GitHub could not be asked about {Owner}/{Repository}.", repository.Key.Owner, repository.Key.Repository);
                Fill(reads, new Failure(repository, ProblemOf(exception)));
            }
        }

        foreach ((long id, List<PullRequestAddress> pulls) in installed)
        {
            try
            {
                string token = await ReadTokenAsync(credentials, id, cancellationToken);
                foreach (PullRequestAddress[] batch in pulls.Chunk(PULL_REQUESTS_PER_QUERY))
                    await QueryAsync(new Query(credentials.ServerAddress, token, batch), reads, cancellationToken);
            }
            catch (GitHubException exception)
            {
                logger.LogWarning(exception, "GitHub installation {Installation} could not be read.", id);
                Fill(reads, new Failure(pulls.Where(address => !reads.ContainsKey(address)), ProblemOf(exception)));
            }
        }

        return reads;
    }

    private async Task<string> ReadTokenAsync(GitHubCredentials credentials, long installationId, CancellationToken cancellationToken)
    {
        HttpRequestMessage request = AsApp(new AppCall(HttpMethod.Post, $"{RestOf(credentials.ServerAddress)}/app/installations/{installationId.ToInvariantString()}/access_tokens"), credentials);
        using JsonDocument answer = await SendAsync(request, cancellationToken) ?? throw Refused("GitHub has no such installation.");
        return answer.RootElement.GetProperty("token").GetString()!;
    }

    private async Task QueryAsync(Query query, Dictionary<PullRequestAddress, PullRequestRead> reads, CancellationToken cancellationToken)
    {
        StringBuilder parameters = new();
        StringBuilder fields = new();
        Dictionary<string, object> variables = new();
        for (int index = 0; index < query.Batch.Count; index++)
        {
            PullRequestAddress address = query.Batch[index];
            string at = index.ToInvariantString();
            parameters.Append(CultureInfo.InvariantCulture, $"$o{at}: String!, $r{at}: String!, $n{at}: Int!, ");
            fields.Append(CultureInfo.InvariantCulture, $"{AliasOf(index)}: repository(owner: $o{at}, name: $r{at}) {{ {PULL_REQUEST_FIELD}(number: $n{at}) {{ {PULL_REQUEST_FIELDS} }} }}\n");
            variables["o" + at] = address.Owner;
            variables["r" + at] = address.Repository;
            variables["n" + at] = address.Number;
        }

        HttpRequestMessage request = new(HttpMethod.Post, GraphQlOf(query.ServerAddress))
        {
            Content = JsonContent.Create(new { query = $"query({parameters}) {{\n{fields}}}", variables }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", query.Token);
        DateTimeOffset askedAt = clock.GetUtcNow();
        using JsonDocument answer = await SendAsync(request, cancellationToken) ?? throw Unanswered("GitHub has no GraphQL API at this address.");
        bool isLimited = answer.RootElement.TryGetProperty("errors", out JsonElement errors)
                         && errors.EnumerateArray().Any(error => error.TryGetProperty("type", out JsonElement type) && type.GetString() == "RATE_LIMITED");
        if (isLimited || !answer.RootElement.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object)
            throw Unanswered("GitHub did not answer the query.");

        for (int index = 0; index < query.Batch.Count; index++)
        {
            PullRequestAddress address = query.Batch[index];
            try
            {
                JsonElement repository = data.GetProperty(AliasOf(index));
                if (repository.ValueKind == JsonValueKind.Object && repository.GetProperty(PULL_REQUEST_FIELD) is { ValueKind: JsonValueKind.Object } pull)
                {
                    reads[address] = new PullRequestRead(SnapshotOf(new PullAnswer(pull, askedAt, HasErrorAt(answer.RootElement, [AliasOf(index), PULL_REQUEST_FIELD, DECISION_FIELD]))));
                    continue;
                }

                logger.LogInformation("GitHub shows the app no pull request {Number} in {Owner}/{Repository}.", address.Number, address.Owner, address.Repository);
                reads[address] = new PullRequestRead(null, Refusal.UnknownPullRequest);
            }
            catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or FormatException)
            {
                logger.LogWarning(exception, "GitHub's answer about pull request {Number} in {Owner}/{Repository} could not be read.", address.Number, address.Owner, address.Repository);
                reads[address] = new PullRequestRead(null, Refusal.GitHubUnreachable);
            }
        }
    }

    /// <summary>The answer to <paramref name="request" />, or null when GitHub has nothing at its address.</summary>
    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.UserAgent.ParseAdd(USER_AGENT);
        request.Headers.Accept.ParseAdd(MEDIA_TYPE);
        try
        {
            using HttpResponseMessage response = await clients.CreateClient(HTTP_CLIENT_NAME).SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            bool isLimited = response.StatusCode == HttpStatusCode.TooManyRequests
                             || response.Headers.RetryAfter is not null
                             || (response.Headers.TryGetValues("x-ratelimit-remaining", out IEnumerable<string>? remaining) && remaining.FirstOrDefault() == "0");
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity or HttpStatusCode.UnavailableForLegalReasons && !isLimited)
                throw Refused($"GitHub answered {(int)response.StatusCode} to {request.RequestUri?.AbsolutePath}.");

            if (response.StatusCode.IsRedirect())
                throw new GitHubException(Refusal.InvalidGitHubAddress, $"GitHub answered {request.RequestUri?.AbsolutePath} with a redirect, which Hasana does not follow.");

            if (!response.IsSuccessStatusCode)
                throw Unanswered($"GitHub answered {(int)response.StatusCode} to {request.RequestUri?.AbsolutePath}.");

            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new GitHubException(Refusal.GitHubUnreachable, $"GitHub did not answer {request.RequestUri?.AbsolutePath}.", exception);
        }
    }

    private HttpRequestMessage AsApp(AppCall call, GitHubCredentials credentials)
    {
        HttpRequestMessage request = new(call.Method, call.Address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SignedTokenOf(credentials));
        return request;
    }

    /// <summary>The short-lived token GitHub takes as proof of being the app.</summary>
    private string SignedTokenOf(GitHubCredentials credentials)
    {
        DateTimeOffset now = clock.GetUtcNow();
        string header = JsonSerializer.Serialize(new { alg = "RS256", typ = "JWT" });
        string claims = JsonSerializer.Serialize(new
        {
            iat = (now - JWT_CLOCK_DRIFT).ToUnixTimeSeconds(),
            exp = (now + JWT_LIFETIME).ToUnixTimeSeconds(),
            iss = credentials.AppId.ToInvariantString(),
        });
        string signed = $"{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header))}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims))}";
        using RSA key = RSA.Create();
        try
        {
            key.ImportFromPem(credentials.PrivateKey);
            return $"{signed}.{Base64Url.EncodeToString(key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            throw new GitHubException(Refusal.GitHubKeysRefused, "The GitHub App's private key is not a PEM RSA key.", exception);
        }
    }

    /// <summary>The name one query gives the repository of its pull request at <paramref name="index" />.</summary>
    private static string AliasOf(int index) => "p" + index.ToInvariantString();

    /// <summary>Whether a GraphQL answer holds an error of the field at <paramref name="path" />.</summary>
    private static bool HasErrorAt(JsonElement answer, IReadOnlyList<string> path) =>
        answer.TryGetProperty("errors", out JsonElement errors)
        && errors.EnumerateArray().Any(error => error.TryGetProperty("path", out JsonElement at) && at.ValueKind == JsonValueKind.Array
                                                && at.EnumerateArray().Select(segment => segment.ToString()).SequenceEqual(path));

    /// <summary>What GitHub says of a pull request; throws when it cannot be read, or when an open one's review decision, or a review that may decide the outcome, is unknown.</summary>
    private static PullRequestSnapshot SnapshotOf(PullAnswer answer)
    {
        JsonElement pull = answer.Pull;
        JsonElement given = pull.GetProperty("latestOpinionatedReviews");
        List<SnapshotReview> reviews = NodesOf(given)
            .Select(ReviewOf)
            .OfType<SnapshotReview>()
            .ToList();
        List<string> requested = NodesOf(pull.GetProperty("reviewRequests"))
            .Select(node => node.GetProperty("requestedReviewer"))
            .Where(reviewer => reviewer.ValueKind == JsonValueKind.Object)
            .Select(reviewer => reviewer.TryGetProperty("login", out JsonElement login) ? login.GetString() : reviewer.TryGetProperty("name", out JsonElement name) ? name.GetString() : null)
            .OfType<string>()
            .ToList();
        PullRequestState state = pull.GetProperty("state").GetString() switch
        {
            "MERGED" => PullRequestState.Merged,
            "CLOSED" => PullRequestState.Closed,
            _ => PullRequestState.Open,
        };
        DateTimeOffset? closedAt = state switch
        {
            PullRequestState.Merged => TimeOf(pull.GetProperty("mergedAt")),
            PullRequestState.Closed => TimeOf(pull.GetProperty("closedAt")),
            _ => null,
        };
        if (state == PullRequestState.Open && answer.IsDecisionUnknown)
            throw new InvalidOperationException("GitHub could not tell the review decision.");

        ReviewDecision? decision = pull.GetProperty(DECISION_FIELD).GetString() switch
        {
            "APPROVED" => ReviewDecision.Approved,
            "CHANGES_REQUESTED" => ReviewDecision.ChangesRequested,
            "REVIEW_REQUIRED" => ReviewDecision.ReviewRequired,
            _ => null,
        };
        bool isDecidedByReviews = state == PullRequestState.Open && (decision is null or ReviewDecision.ChangesRequested);
        if (isDecidedByReviews && NodesOf(given).Count() < given.GetProperty("nodes").GetArrayLength())
            throw new InvalidOperationException("GitHub hides a review that may decide the outcome.");

        JsonElement author = pull.GetProperty("author");
        PullRequestSize size = new(pull.GetProperty("additions").GetInt32(), pull.GetProperty("deletions").GetInt32(), pull.GetProperty("changedFiles").GetInt32());
        return new PullRequestSnapshot(pull.GetProperty("title").GetString() ?? string.Empty, state, author.ValueKind == JsonValueKind.Object ? author.GetProperty("login").GetString()!.CutTo(PullRequest.MAX_NAME_LENGTH) : null,
            pull.GetProperty("createdAt").GetDateTimeOffset(), closedAt, pull.GetProperty("isDraft").GetBoolean(), BranchOf(pull, "headRefName"), BranchOf(pull, "baseRefName"), size,
            decision, reviews, requested, answer.AskedAt);
    }

    private static string BranchOf(JsonElement pull, string field) => pull.GetProperty(field).GetString()!.CutTo(PullRequest.MAX_BRANCH_LENGTH);

    /// <summary>The nodes of a GraphQL connection, without its null ones.</summary>
    private static IEnumerable<JsonElement> NodesOf(JsonElement connection) =>
        connection.GetProperty("nodes").EnumerateArray().Where(node => node.ValueKind != JsonValueKind.Null);

    private static DateTimeOffset? TimeOf(JsonElement time) => time.ValueKind == JsonValueKind.Null ? null : time.GetDateTimeOffset();

    private static SnapshotReview? ReviewOf(JsonElement review)
    {
        Verdict? kind = review.GetProperty("state").GetString() switch
        {
            "APPROVED" => Verdict.Approve,
            "CHANGES_REQUESTED" => Verdict.RequestChanges,
            _ => null,
        };
        JsonElement author = review.GetProperty("author");
        if (kind is null || author.ValueKind != JsonValueKind.Object)
            return null;

        return new SnapshotReview(review.GetProperty("id").GetString()!, author.GetProperty("login").GetString()!,
            author.GetProperty("__typename").GetString() == "Bot", kind.Value, review.GetProperty("submittedAt").GetDateTimeOffset());
    }

    private static void Fill(Dictionary<PullRequestAddress, PullRequestRead> reads, Failure failure)
    {
        foreach (PullRequestAddress address in failure.Addresses)
            reads[address] = PullRequestRead.OfFailedRequest(failure.Problem);
    }

    /// <summary>What a failed read says of the pull requests asked about: GitHub did not answer, or Hasana cannot read them.</summary>
    private static Refusal ProblemOf(GitHubException exception) =>
        exception.Reason == Refusal.GitHubUnreachable ? Refusal.GitHubUnreachable : Refusal.UnknownPullRequest;

    private static string RestOf(string serverAddress) => serverAddress == GitHubConnection.PUBLIC_SERVER ? "https://api.github.com" : serverAddress + "/api/v3";

    private static string GraphQlOf(string serverAddress) => serverAddress == GitHubConnection.PUBLIC_SERVER ? "https://api.github.com/graphql" : serverAddress + "/api/graphql";

    private static GitHubException Refused(string message) => new(Refusal.GitHubKeysRefused, message);

    private static GitHubException Unanswered(string message) => new(Refusal.GitHubUnreachable, message);

    private readonly record struct AppCall(HttpMethod Method, string Address);

    private readonly record struct Failure(IEnumerable<PullRequestAddress> Addresses, Refusal Problem);

    private readonly record struct PullAnswer(JsonElement Pull, DateTimeOffset AskedAt, bool IsDecisionUnknown);

    private readonly record struct Query(string ServerAddress, string Token, IReadOnlyList<PullRequestAddress> Batch);
}
