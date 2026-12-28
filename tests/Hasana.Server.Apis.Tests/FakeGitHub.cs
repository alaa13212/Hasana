using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     GitHub answering Hasana's HTTP calls in-process: the app's REST endpoints and the GraphQL query that reads pull
///     requests, in the shapes of GitHub's schema, for the pull requests a test puts on it.
/// </summary>
internal sealed class FakeGitHub : HttpMessageHandler
{
    public const long APP_ID = 4242;
    public const string SLUG = "hasana-alnoor";
    public const string WEBHOOK_SECRET = "the-webhook-secret-of-the-app";
    public const string MANIFEST_CODE = "a-code-github-sends-back";

    private static readonly Lazy<string> KEY = new(() =>
    {
        using RSA key = RSA.Create(2048);
        return key.ExportRSAPrivateKeyPem();
    });

    /// <summary>The private key of the app, as GitHub hands it out.</summary>
    public static string PrivateKey => KEY.Value;

    private readonly ConcurrentDictionary<string, FakePullRequest> _pulls = new();
    private readonly ConcurrentQueue<TaskCompletionSource> _holds = new();
    private int _queries;
    private int _calls;

    /// <summary>The repositories, as <c>owner/name</c>, the app is not installed on.</summary>
    public ConcurrentDictionary<string, bool> Uninstalled { get; } = new();

    /// <summary>What GitHub answers a call about the app on a repository, named as <c>owner/name</c>, with instead.</summary>
    public ConcurrentDictionary<string, HttpStatusCode> Barred { get; } = new();

    /// <summary>Whether the app's installation is suspended.</summary>
    public bool IsSuspended { get; set; }

    /// <summary>Whether GitHub answers every call with a server error.</summary>
    public bool IsDown { get; set; }

    /// <summary>Whether GitHub refuses the app's keys.</summary>
    public bool ShouldRefuseKeys { get; set; }

    /// <summary>Whether GitHub answers every call with a redirect.</summary>
    public bool IsMoved { get; set; }

    /// <summary>What happens while Hasana waits for the app GitHub names for its keys or a manifest code, or null for nothing.</summary>
    public Func<Task>? WhileAppIsRead { get; set; }

    /// <summary>How many calls of any kind Hasana has made.</summary>
    public int Calls => _calls;

    /// <summary>How many GraphQL queries Hasana has sent.</summary>
    public int Queries => _queries;

    /// <summary>The signature GitHub sends with a delivery of <paramref name="body" /> signed with <paramref name="secret" />.</summary>
    public static string Sign(byte[] body, string secret = WEBHOOK_SECRET) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    /// <summary>Keeps back the answer to the next query not yet held, as it stood when asked, until the source is completed.</summary>
    public TaskCompletionSource Hold()
    {
        TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _holds.Enqueue(hold);
        return hold;
    }

    /// <summary>The pull request of <paramref name="repository" /> of <c>Alnoor</c> with <paramref name="number" />, created open with nobody asked when new.</summary>
    public FakePullRequest Pull(int number, string repository = "Site") =>
        _pulls.GetOrAdd($"alnoor/{repository.ToLowerInvariant()}#{number.ToString(CultureInfo.InvariantCulture)}", _ => new FakePullRequest(number, repository));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (IsDown)
            return new HttpResponseMessage(HttpStatusCode.BadGateway);
        if (IsMoved)
            return new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri("https://elsewhere.example/") } };

        string[] path = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        if (path is ["api", "v3", ..])
            path = path[2..];
        else if (path is ["api", "graphql"])
            path = path[1..];

        if (path is ["app"] or ["app-manifests", ..] && WhileAppIsRead is { } happening)
            await happening();

        return path switch
        {
            ["app"] => ShouldRefuseKeys ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : Json(new JsonObject { ["slug"] = SLUG }),
            ["app-manifests", MANIFEST_CODE, "conversions"] => Json(new JsonObject { ["id"] = APP_ID, ["slug"] = SLUG, ["pem"] = PrivateKey, ["webhook_secret"] = WEBHOOK_SECRET }),
            ["repos", var owner, var name, "installation"] when Barred.TryGetValue($"{owner}/{name}", out HttpStatusCode status) => new HttpResponseMessage(status),
            ["repos", var owner, var name, "installation"] => Uninstalled.ContainsKey($"{owner}/{name}") ? new HttpResponseMessage(HttpStatusCode.NotFound) : Json(new JsonObject { ["id"] = 1 }),
            ["app", "installations", _, "access_tokens"] => IsSuspended ? new HttpResponseMessage(HttpStatusCode.Forbidden) : Json(new JsonObject { ["token"] = "an-installation-token" }),
            ["graphql"] => await HeldAsync(Json(Answer(JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!["variables"]!.AsObject())), cancellationToken),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private async Task<HttpResponseMessage> HeldAsync(HttpResponseMessage answer, CancellationToken cancellationToken)
    {
        if (_holds.TryDequeue(out TaskCompletionSource? hold))
            await hold.Task.WaitAsync(cancellationToken);

        return answer;
    }

    private static HttpResponseMessage Json(JsonNode body) => new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    private JsonObject Answer(JsonObject variables)
    {
        Interlocked.Increment(ref _queries);
        JsonObject data = new();
        JsonArray errors = new();
        for (int index = 0; variables[$"o{index}"] is { } owner; index++)
        {
            string key = $"{owner.GetValue<string>()}/{variables[$"r{index}"]!.GetValue<string>()}#{variables[$"n{index}"]!.GetValue<int>().ToString(CultureInfo.InvariantCulture)}";
            JsonObject? found = _pulls.TryGetValue(key, out FakePullRequest? pull) && !pull.IsMissing ? pull.ToJson() : null;
            data[$"p{index}"] = new JsonObject { ["pullRequest"] = found };
            if (found is null)
                errors.Add((JsonNode)new JsonObject { ["type"] = "NOT_FOUND", ["path"] = new JsonArray($"p{index}", "pullRequest") });
            else if (pull!.IsDecisionFailing)
                errors.Add((JsonNode)new JsonObject { ["message"] = "Something went wrong.", ["path"] = new JsonArray($"p{index}", "pullRequest", "reviewDecision") });
        }

        JsonObject answer = new() { ["data"] = data };
        if (errors.Count > 0)
            answer["errors"] = errors;

        return answer;
    }
}
