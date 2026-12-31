using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Hasana.Server.Apis.Tests;

/// <summary>Slack answering Hasana's HTTP calls in-process, in the shapes of its Web API: it knows two workspaces, signs people in, tells of its channels, who is in them and what they posted, and takes messages, refuses them as the test says, or never answers.</summary>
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

    /// <summary>The channels of the workspace, by id.</summary>
    public ConcurrentDictionary<string, FakeSlackChannel> Channels { get; } = new();

    /// <summary>The accounts of the workspace and of others it shares channels with, by id.</summary>
    public ConcurrentDictionary<string, FakeSlackAccount> Accounts { get; } = new();

    /// <summary>The messages people, bots and Slack itself posted in the channels, each channel's oldest first.</summary>
    public ConcurrentQueue<(string Channel, JsonObject Message)> Posted { get; } = new();

    /// <summary>The permissions of the tokens.</summary>
    public IReadOnlyList<string> Permissions { get; set; } = ["chat:write", "channels:read", "channels:history", "groups:read", "groups:history", "users:read", "users:read.email"];

    /// <summary>How many entries of a list a page has.</summary>
    public int PageSize { get; set; } = 100;

    /// <summary>The codes the calls of each method of the Web API but messages are refused with, by the method's name.</summary>
    public ConcurrentDictionary<string, string> Errors { get; } = new();

    /// <summary>The channel that alone is refused with <see cref="Errors" />; null for all.</summary>
    public string? RefusedChannel { get; set; }

    /// <summary>The methods of the Web API that are never answered.</summary>
    public ConcurrentDictionary<string, bool> SilentMethods { get; } = new();

    /// <summary>What the calls of each method wait for before they are answered, by the method's name.</summary>
    public ConcurrentDictionary<string, Task> HeldMethods { get; } = new();

    /// <summary>The methods asked for, oldest first.</summary>
    public ConcurrentQueue<string> Calls { get; } = new();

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

    /// <summary>The messages taken for <paramref name="account" />, as text, oldest first.</summary>
    public IReadOnlyList<string> TextsTo(string account) => Messages.Where(message => message["channel"]!.GetValue<string>() == account).Select(message => message["text"]!.GetValue<string>()).ToList();

    /// <summary><paramref name="moment" /> as Slack writes the time of a message.</summary>
    public static string TimeOf(DateTimeOffset moment) => (moment.ToUnixTimeMilliseconds() / 1000m).ToString("0.000000", CultureInfo.InvariantCulture);

    /// <summary>Signs <paramref name="account" /> in at the address Hasana sent the browser to, and gives the code and state Slack sends it back with.</summary>
    public (string Code, string State) SignInAt(string address, string account)
    {
        NameValueCollection query = HttpUtility.ParseQueryString(new Uri(address).Query);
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
            "https://slack.com/api/auth.test" => Permitted(TellOfToken(request.Headers.Authorization?.Parameter)),
            "https://slack.com/api/openid.connect.token" => Redeem(await request.Content!.ReadAsStringAsync(cancellationToken)),
            "https://slack.com/api/chat.postMessage" => await TakeAsync(request, cancellationToken),
            _ => await TellOfWorkspaceAsync(method.Split('/')[^1], request, cancellationToken),
        };
    }

    /// <summary>Answers a call about channels and people, one page at a time.</summary>
    private async Task<HttpResponseMessage> TellOfWorkspaceAsync(string method, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls.Enqueue(method);
        NameValueCollection form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(cancellationToken));
        if (SilentMethods.ContainsKey(method))
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
        if (HeldMethods.TryGetValue(method, out Task? released))
            await released.WaitAsync(cancellationToken);
        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: TOKEN or NEW_TOKEN or OTHER_WORKSPACE_TOKEN })
            return Refuse("invalid_auth");
        if (Errors.TryGetValue(method, out string? error) && (RefusedChannel is null || RefusedChannel == form["channel"]))
            return Refuse(error);

        FakeSlackChannel? channel = form["channel"] is { } id ? Channels.GetValueOrDefault(id) : null;
        string channels = channel is { IsPrivate: true } ? "groups" : "channels";
        string needed = method switch
        {
            "conversations.history" => $"{channels}:history",
            _ when method.StartsWith("users.", StringComparison.Ordinal) => "users:read",
            _ => $"{channels}:read",
        };
        if (!Permissions.Contains(needed))
            return Refuse("missing_scope");

        return method switch
        {
            "conversations.list" => Page(("channels", Channels.OrderBy(entry => entry.Key).Where(entry => !entry.Value.IsArchived && (entry.Value.HasApp || !entry.Value.IsPrivate)).Select(entry => DescribeChannel(entry.Key, entry.Value))), form),
            "conversations.info" when channel is not null => Answer(new JsonObject { ["ok"] = true, ["channel"] = DescribeChannel(form["channel"]!, channel) }),
            "conversations.members" when channel is not null => Page(("members", channel.Members.Select(member => (JsonNode)member)), form),
            "conversations.history" when channel is not null => Page(("messages", Posted.Where(post => post.Channel == form["channel"] && IsFrom(post.Message, form)).Reverse().Select(post => post.Message.DeepClone())), form),
            "users.list" => Page(("members", Accounts.OrderBy(entry => entry.Key).Where(entry => !entry.Value.IsOfOtherWorkspace).Select(entry => DescribeAccount(entry.Key, entry.Value))), form),
            "users.info" when Accounts.TryGetValue(form["user"]!, out FakeSlackAccount? account) => Answer(new JsonObject { ["ok"] = true, ["user"] = DescribeAccount(form["user"]!, account) }),
            "users.info" => Refuse("user_not_found"),
            "conversations.info" or "conversations.members" or "conversations.history" => Refuse("channel_not_found"),
            _ => throw new InvalidOperationException($"Slack has no {method} here."),
        };
    }

    /// <summary>Whether <paramref name="message" /> is from the moment on that <paramref name="form" /> asks for.</summary>
    private static bool IsFrom(JsonObject message, NameValueCollection form)
    {
        int order = decimal.Parse(message["ts"]!.GetValue<string>(), CultureInfo.InvariantCulture).CompareTo(decimal.Parse(form["oldest"]!, CultureInfo.InvariantCulture));
        return order > 0 || (order == 0 && form["inclusive"] == "true");
    }

    private static JsonNode DescribeChannel(string id, FakeSlackChannel channel)
    {
        JsonObject described = new() { ["id"] = id, ["name"] = channel.Name, ["is_archived"] = channel.IsArchived, ["is_private"] = channel.IsPrivate, ["is_member"] = channel.HasApp };
        if (channel.IsReadOnly is { } isReadOnly)
            described["is_read_only"] = isReadOnly;

        return described;
    }

    /// <summary>The code a message to <paramref name="channel" /> is refused with for how the channel stands; null when it takes it.</summary>
    private string? RefusalOf(FakeSlackChannel channel) => channel switch
    {
        _ when !Permissions.Contains("chat:write") => "missing_scope",
        { HasApp: false } => channel.IsPrivate ? "channel_not_found" : "not_in_channel",
        { IsArchived: true } => "is_archived",
        { IsReadOnly: true } => "restricted_action_read_only_channel",
        _ => null,
    };

    private JsonNode DescribeAccount(string id, FakeSlackAccount account) => new JsonObject
    {
        ["id"] = id,
        ["name"] = id.ToLowerInvariant(),
        ["real_name"] = account.RealName,
        ["is_bot"] = account.IsBot,
        ["deleted"] = account.IsClosed,
        ["profile"] = new JsonObject
        {
            ["display_name"] = account.DisplayName,
            ["real_name"] = account.RealName,
            ["email"] = Permissions.Contains("users:read.email") ? account.Email : null,
            ["status_emoji"] = account.StatusEmoji,
            ["status_text"] = account.StatusText,
            ["status_expiration"] = account.StatusEndsAt?.ToUnixTimeSeconds() ?? 0,
        },
    };

    /// <summary>The page of <paramref name="list" /> that <paramref name="form" /> asks for.</summary>
    private HttpResponseMessage Page((string Name, IEnumerable<JsonNode> Items) list, NameValueCollection form)
    {
        Assert.InRange(int.Parse(form["limit"]!, CultureInfo.InvariantCulture), 1, 999);
        int start = form["cursor"] is { Length: > 0 } cursor ? int.Parse(cursor["after-".Length..], CultureInfo.InvariantCulture) : 0;
        List<JsonNode> all = list.Items.ToList();
        int end = Math.Min(start + PageSize, all.Count);
        return Answer(new JsonObject
        {
            ["ok"] = true,
            [list.Name] = new JsonArray([.. all[start..end]]),
            ["response_metadata"] = new JsonObject { ["next_cursor"] = end < all.Count ? $"after-{end}" : string.Empty },
        });
    }

    private HttpResponseMessage Permitted(HttpResponseMessage answer)
    {
        answer.Headers.Add("X-OAuth-Scopes", string.Join(',', Permissions));
        return answer;
    }

    private HttpResponseMessage TellOfToken(string? token) => token switch
    {
        _ when Errors.TryGetValue("auth.test", out string? error) => Refuse(error),
        TOKEN or NEW_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = WORKSPACE_NAME, ["team_id"] = WORKSPACE, ["bot_id"] = "B01" }),
        OTHER_WORKSPACE_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = "Other", ["team_id"] = OTHER_WORKSPACE, ["bot_id"] = "B02" }),
        PERSONS_TOKEN => Answer(new JsonObject { ["ok"] = true, ["team"] = WORKSPACE_NAME, ["team_id"] = WORKSPACE }),
        _ => Refuse("invalid_auth"),
    };

    private HttpResponseMessage Redeem(string body)
    {
        NameValueCollection form = HttpUtility.ParseQueryString(body);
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
        Task? held = HeldUntil;
        Interlocked.Increment(ref _asked);
        JsonObject message = (await request.Content!.ReadFromJsonAsync<JsonObject>(cancellationToken))!;
        string account = message["channel"]!.GetValue<string>();
        if (IsSilent && AnsweredAccount != account)
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);

        if (held is { } released)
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
        if (Channels.TryGetValue(account, out FakeSlackChannel? channel) && RefusalOf(channel) is { } refusal)
            return Refuse(refusal);

        _taken.Enqueue(message);
        return Answer(new JsonObject { ["ok"] = true });
    }

    private static HttpResponseMessage Refuse(string error) => Answer(new JsonObject { ["ok"] = false, ["error"] = error });

    private static HttpResponseMessage Answer(JsonObject answer) => new(HttpStatusCode.OK) { Content = JsonContent.Create(answer) };

    private sealed record SignIn(string Account, string Workspace, string Nonce, string ReturnAddress);
}
