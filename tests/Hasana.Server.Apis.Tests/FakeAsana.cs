using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Asana answering Hasana's HTTP calls in-process with recorded replies, among them its rate-limit reply: the workspace, its
///     two projects, their tasks and the files attached to them. A record holds only the fields
///     a call asks for, and one inside it its type only when that is asked for.
/// </summary>
internal sealed class FakeAsana : HttpMessageHandler
{
    public const string TOKEN = "1/1200000000000001:aaaabbbbccccdddd";
    public const string SECOND_TOKEN = "1/1200000000000002:eeeeffff00001111";

    private const string API_PATH = "/api/1.0/";

    /// <summary>What Asana gives of each project and portfolio a portfolio lists, whatever is asked for.</summary>
    private static readonly string[] COMPACT_FIELDS = ["name", "resource_subtype"];

    private static readonly Dictionary<string, bool> KNOWN_TOKENS = new() { [TOKEN] = true, [SECOND_TOKEN] = true };
    private static readonly Dictionary<string, string> KNOWN_FILES = new() { ["3001"] = "a picture", ["3003"] = "the plan" };

    private readonly ConcurrentDictionary<string, TimeSpan> _limits = new();
    private readonly ConcurrentQueue<string> _asked = new();
    private readonly ConcurrentDictionary<string, Gate> _gates = new();

    /// <summary>The tokens Asana takes.</summary>
    public ConcurrentDictionary<string, bool> Tokens { get; } = new(KNOWN_TOKENS);

    /// <summary>The content of each attached file.</summary>
    public ConcurrentDictionary<string, string> Files { get; } = new(KNOWN_FILES);

    /// <summary>Recorded replies replaced for one test, by the path asked.</summary>
    public ConcurrentDictionary<string, string> Changed { get; } = new();

    /// <summary>The status of the reply for each path or download address answered with an error, or for one page of a path after <c>?offset=</c>.</summary>
    public ConcurrentDictionary<string, HttpStatusCode> Errors { get; } = new();

    /// <summary>Where each download address that has moved redirects to.</summary>
    public ConcurrentDictionary<string, string> Moved { get; } = new();

    /// <summary>The download addresses answered with headers whose content never comes.</summary>
    public ConcurrentBag<string> Stalled { get; } = new();

    /// <summary>Whether Asana answers every call with a server error.</summary>
    public bool IsDown { get; set; }

    /// <summary>Every path asked, in order: below the API's root for the API, the whole address for a download.</summary>
    public IReadOnlyList<string> Asked => _asked.ToList();

    /// <summary>The token each call to the API carried, in order.</summary>
    public ConcurrentQueue<string> Used { get; } = new();

    /// <summary>Answers the next call for <paramref name="path" /> with the rate-limit reply, asking to wait <paramref name="retryAfter" />.</summary>
    public void Limit(string path, TimeSpan retryAfter) => _limits[path] = retryAfter;

    /// <summary>Keeps the next call for <paramref name="path" /> unanswered until the returned gate is opened.</summary>
    public Gate Hold(string path) => _gates[path] = new Gate();

    /// <summary>How many times <paramref name="path" /> was asked.</summary>
    public int TimesAsked(string path) => _asked.Count(asked => asked == path);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage answer = Answer(request);
        string address = request.RequestUri!.AbsoluteUri;
        foreach (string path in _gates.Keys)
        {
            if (!address.Contains(path, StringComparison.Ordinal) || !_gates.TryRemove(path, out Gate? gate))
                continue;

            gate.Reached.TrySetResult();
            await gate.Opened.Task.WaitAsync(cancellationToken);
        }

        return answer;
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string? Recorded(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Payloads", $"asana-{name}.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        Uri address = request.RequestUri!;
        if (!address.AbsolutePath.StartsWith(API_PATH, StringComparison.Ordinal))
        {
            _asked.Enqueue(address.AbsoluteUri);
            if (Moved.TryGetValue(address.AbsoluteUri, out string? next))
                return new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(next, UriKind.RelativeOrAbsolute) } };

            if (Errors.TryGetValue(address.AbsoluteUri, out HttpStatusCode refused))
                return Reply(refused, """{"errors":[]}""");

            if (Stalled.Contains(address.AbsoluteUri))
                return new HttpResponseMessage { Content = new StreamContent(new Pipe().Reader.AsStream()) };

            string file = Files[address.Segments[^1]];
            return request.Headers.Authorization is null
                ? new HttpResponseMessage { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(file)) }
                : Reply(HttpStatusCode.BadRequest, """{"errors":[]}""");
        }

        System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(address.Query);
        string asked = address.AbsolutePath[API_PATH.Length..];
        if (query["parent"] is { } parent)
            asked = $"{asked}/{parent}";
        if (query["supported_goal"] is { } goal)
            asked = $"{asked}/{goal}";
        if ((query["project"] ?? query["team"]) is { } holder)
            asked = $"{asked}/of/{holder}";
        if (asked is "users" or "portfolios" or "goals" && query["workspace"] is { } workspaceGid)
            asked = $"workspaces/{workspaceGid}/{asked}";
        else if (asked == "portfolio_memberships" && query["user"] == "me")
            asked = $"workspaces/{query["workspace"]}/{asked}";
        else if (asked == "users/me/favorites" && query["resource_type"] == "portfolio")
            asked = $"workspaces/{query["workspace"]}/favorites";
        else if (asked.EndsWith("/users", StringComparison.Ordinal) && query["limit"] is not null)
            return Reply(HttpStatusCode.BadRequest, """{"errors":[]}""");

        _asked.Enqueue(asked);
        string page = query["offset"] is { } offset ? $"{asked}?offset={offset}" : asked;
        AuthenticationHeaderValue? token = request.Headers.Authorization;
        Used.Enqueue(token?.Parameter ?? string.Empty);
        if (token?.Parameter is not { } sent || !Tokens.ContainsKey(sent))
            return Reply(HttpStatusCode.Unauthorized, Recorded("not-authorized")!);
        if (IsDown)
            return Reply(HttpStatusCode.ServiceUnavailable, """{"errors":[]}""");

        if (_limits.TryRemove(page, out TimeSpan retryAfter))
        {
            HttpResponseMessage limited = Reply(HttpStatusCode.TooManyRequests, Recorded("rate-limited")!);
            limited.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter);
            return limited;
        }

        if (Errors.TryGetValue(asked, out HttpStatusCode error) || Errors.TryGetValue(page, out error))
            return Reply(error, """{"errors":[]}""");
        Changed.TryGetValue(page, out string? changed);
        if (changed is null && asked.EndsWith("/custom_fields", StringComparison.Ordinal))
            return Reply(HttpStatusCode.PaymentRequired, Recorded("payment-required")!);

        string json = changed ?? Recorded(NameOf(asked.Split('/'), query["offset"])) ?? """{"data":[]}""";
        string[]? fields = asked.Split('/') is ["portfolios", _, "items"] ? COMPACT_FIELDS : query["opt_fields"]?.Split(',');
        return Reply(HttpStatusCode.OK, fields is null ? json : Only(json, fields));
    }

    /// <summary><paramref name="reply" /> with only <paramref name="fields" /> and what Asana always gives.</summary>
    private static string Only(string reply, string[] fields)
    {
        if (JsonNode.Parse(reply) is not JsonObject answer)
            return reply;

        Keep(answer["data"], [.. fields, "resource_type"]);
        return answer.ToJsonString();
    }

    /// <summary>Removes from <paramref name="node" /> what <paramref name="fields" /> do not name, but for what Asana always gives.</summary>
    private static void Keep(JsonNode? node, string[] fields)
    {
        foreach (JsonNode? item in node as JsonArray ?? [])
            Keep(item, fields);

        if (node is not JsonObject record)
            return;

        foreach (string name in record.Select(property => property.Key).Where(key => key != "gid").ToList())
        {
            if (!fields.Any(field => field == name || field.StartsWith($"{name}.", StringComparison.Ordinal)))
                record.Remove(name);
            else
                Keep(record[name], fields.Where(field => field.StartsWith($"{name}.", StringComparison.Ordinal)).Select(field => field[(name.Length + 1)..]).ToArray());
        }
    }

    /// <summary>The name of the recording of what <paramref name="path" /> asks for.</summary>
    private static string NameOf(string[] path, string? offset) => path switch
    {
        ["workspaces"] => "workspaces",
        ["workspaces", var workspace, "workspace_memberships"] => $"memberships-{workspace}",
        ["workspaces", var workspace, var list] => offset is null ? $"{list}-{workspace}" : $"{list}-{workspace}-{offset}",
        ["projects", var project] => $"project-{project}",
        ["portfolios", var portfolio] => $"portfolio-{portfolio}",
        ["portfolios", var portfolio, var list] => $"{list}-{portfolio}",
        ["memberships", var parent] => $"memberships-{parent}",
        ["status_updates", var parent] => $"status_updates-{parent}",
        ["projects", var project, var list] => $"{list}-{project}",
        ["tasks", var task, var list] => $"{list}-{task}",
        ["attachments", var task] when task.StartsWith('2') => $"attachments-{task}",
        ["attachments", var attachment] => $"attachment-{attachment}",
        _ => "missing",
    };

    /// <summary>A call held unanswered.</summary>
    public sealed class Gate
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
