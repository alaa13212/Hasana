using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Hasana.Server.Apis.Tests;

/// <summary>Slack answering Hasana's HTTP calls in-process, in the shapes of its Web API: it knows two workspaces, signs people in, and takes messages, refuses them as the test says, or never answers.</summary>
internal sealed class FakeSlack : HttpMessageHandler
{
    public const string TOKEN = "xoxb-alnoor-first";
    public const string NEW_TOKEN = "xoxb-alnoor-second";
    public const string OTHER_WORKSPACE_TOKEN = "xoxb-other";
    public const string PERSONS_TOKEN = "xoxp-a-person";
    public const string CLIENT_ID = "1234.5678";
    public const string CLIENT_SECRET = "a-client-secret";
    public const string WORKSPACE = "T0ALNOOR";
    public const string OTHER_WORKSPACE = "T0OTHER";
    public const string WORKSPACE_NAME = "Al Noor <Studio>";

    private readonly ConcurrentQueue<JsonObject> _taken = new();
    private readonly ConcurrentDictionary<string, SignIn> _signIns = new();
    private int _asked;

    /// <summary>The messages taken, oldest first, as they arrived.</summary>
    public IReadOnlyList<JsonObject> Messages => _taken.ToList();

    /// <summary>How many messages reached Slack, taken or not.</summary>
    public int Asked => Volatile.Read(ref _asked);

    /// <summary>The code every message is refused with; null to take it.</summary>
    public string? Error { get; set; }

    /// <summary>The one account whose messages <see cref="Error" /> answers; null for every account.</summary>
    public string? RefusedAccount { get; set; }

    /// <summary>The status every message is answered with in place of an answer; null for an answer.</summary>
    public HttpStatusCode? Status { get; set; }

    /// <summary>How long an answer with <see cref="Status" /> asks to wait.</summary>
    public TimeSpan? RetryAfter { get; set; }

    /// <summary>Whether no message is ever answered.</summary>
    public bool IsSilent { get; set; }

    /// <summary>The one account whose messages are answered while <see cref="IsSilent" />; null for none.</summary>
    public string? AnsweredAccount { get; set; }

    /// <summary>What every message waits for before it is answered; null for nothing.</summary>
    public Task? HeldUntil { get; set; }

    /// <summary>Whether every call but a message is answered with a page that is no JSON.</summary>
    public bool IsDown { get; set; }

    /// <summary>The workspace people sign in to.</summary>
    public string SignInWorkspace { get; set; } = WORKSPACE;

    public void Reset()
    {
        _taken.Clear();
        _signIns.Clear();
        _asked = 0;
        Error = null;
        RefusedAccount = null;
        Status = null;
        RetryAfter = null;
        IsSilent = false;
        AnsweredAccount = null;
        HeldUntil = null;
        IsDown = false;
        SignInWorkspace = WORKSPACE;
    }

    /// <summary>The messages taken for <paramref name="account" />, as text, oldest first.</summary>
    public IReadOnlyList<string> TextsTo(string account) => Messages.Where(message => message["channel"]!.GetValue<string>() == account).Select(message => message["text"]!.GetValue<string>()).ToList();

    /// <summary>Signs <paramref name="account" /> in at the address Hasana sent the browser to, and gives the code and state Slack sends it back with.</summary>
    public (string Code, string State) SignInAt(string address, string account)
    {
        System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(new Uri(address).Query);
        Assert.StartsWith("https://slack.com/openid/connect/authorize?", address, StringComparison.Ordinal);
        Assert.Equal(("code", "openid", CLIENT_ID), (query["response_type"], query["scope"], query["client_id"]));
        string code = Guid.NewGuid().ToString();
        _signIns[code] = new SignIn(account, SignInWorkspace, query["nonce"]!, query["redirect_uri"]!);
        return (code, query["state"]!);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        string method = request.RequestUri!.AbsoluteUri;
        if (IsDown && !method.EndsWith("chat.postMessage", StringComparison.Ordinal))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Down</html>") };

        return method switch
        {
            "https://slack.com/api/auth.test" => TellOfToken(request.Headers.Authorization?.Parameter),
            "https://slack.com/api/openid.connect.token" => Redeem(await request.Content!.ReadAsStringAsync(cancellationToken)),
            "https://slack.com/api/chat.postMessage" => await TakeAsync(request, cancellationToken),
            _ => throw new InvalidOperationException($"Slack has no {method} here."),
        };
    }

    private static HttpResponseMessage TellOfToken(string? token) => token switch
    {
        TOKEN or NEW_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = WORKSPACE_NAME, ["team_id"] = WORKSPACE, ["bot_id"] = "B01" }),
        OTHER_WORKSPACE_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = "Other", ["team_id"] = OTHER_WORKSPACE, ["bot_id"] = "B02" }),
        PERSONS_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = WORKSPACE_NAME, ["team_id"] = WORKSPACE }),
        _ => Refuse("invalid_auth"),
    };

    private HttpResponseMessage Redeem(string body)
    {
        System.Collections.Specialized.NameValueCollection form = HttpUtility.ParseQueryString(body);
        if (form["client_id"] != CLIENT_ID)
            return Refuse("invalid_client_id");
        if (form["client_secret"] != CLIENT_SECRET)
            return Refuse("bad_client_secret");
        if (form["grant_type"] != "authorization_code" || !_signIns.TryRemove(form["code"]!, out SignIn? signIn))
            return Refuse("invalid_code");
        if (form["redirect_uri"] != signIn.ReturnAddress)
            return Refuse("bad_redirect_uri");

        string idToken = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://slack.com",
            Audience = CLIENT_ID,
            Expires = new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Claims = new Dictionary<string, object> { ["nonce"] = signIn.Nonce, ["https://slack.com/user_id"] = signIn.Account, ["https://slack.com/team_id"] = signIn.Workspace },
        });
        return Answer(new JsonObject { ["ok"] = true, ["access_token"] = "xoxp-unused", ["token_type"] = "Bearer", ["id_token"] = idToken });
    }

    private async Task<HttpResponseMessage> TakeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _asked);
        JsonObject message = (await request.Content!.ReadFromJsonAsync<JsonObject>(cancellationToken))!;
        string account = message["channel"]!.GetValue<string>();
        if (IsSilent && AnsweredAccount != account)
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);

        if (HeldUntil is { } released)
            await released.WaitAsync(cancellationToken);

        if (Status is { } status)
        {
            HttpResponseMessage trouble = new(status);
            if (RetryAfter is { } wait)
                trouble.Headers.RetryAfter = new(wait);

            return trouble;
        }

        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: TOKEN or NEW_TOKEN or OTHER_WORKSPACE_TOKEN })
            return Refuse("invalid_auth");
        if (Error is { } error && (RefusedAccount is null || RefusedAccount == account))
            return Refuse(error);

        _taken.Enqueue(message);
        return Answer(new JsonObject { ["ok"] = true });
    }

    private static HttpResponseMessage Refuse(string error) => Answer(new JsonObject { ["ok"] = false, ["error"] = error });

    private static HttpResponseMessage Answer(JsonObject answer) => new(HttpStatusCode.OK) { Content = JsonContent.Create(answer) };

    private sealed record SignIn(string Account, string Workspace, string Nonce, string ReturnAddress);
}
