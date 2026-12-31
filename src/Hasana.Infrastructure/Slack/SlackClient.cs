using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackClient(IHttpClientFactory clients, TimeProvider clock, ILogger<SlackClient> logger) : ISlackClient
{
    /// <summary>The name of the <see cref="HttpClient" /> that reaches Slack.</summary>
    public const string HTTP_CLIENT_NAME = "Slack";

    private const string API = "https://slack.com/api/";
    private const string TOKEN_TEST = "auth.test";
    private const string SIGN_IN_TOKEN = "openid.connect.token";
    private const string POST_MESSAGE = "chat.postMessage";
    private const string LIST_CHANNELS = "conversations.list";
    private const string FIND_CHANNEL = "conversations.info";
    private const string LIST_MEMBERS = "conversations.members";
    private const string LIST_MESSAGES = "conversations.history";
    private const string LIST_ACCOUNTS = "users.list";
    private const string FIND_ACCOUNT = "users.info";
    private const string CHANNEL = "channel";
    private const string CURSOR = "cursor";
    private const string LIMIT = "limit";
    private const string FROM = "oldest";
    private const string WITH_FIRST_MOMENT = "inclusive";
    private const string USER = "user";
    private const string CHANNEL_TYPES = "types";
    private const string PUBLIC_AND_PRIVATE = "public_channel,private_channel";
    private const string WITHOUT_ARCHIVED = "exclude_archived";
    private const string YES = "true";

    /// <summary>The header in which Slack names the permissions of the token it was asked with.</summary>
    private const string PERMISSIONS_HEADER = "X-OAuth-Scopes";

    /// <summary>The most entries of a list Slack gives in one page.</summary>
    private const int PAGE_SIZE = 999;

    private const string BEARER_SCHEME = "Bearer";

    /// <summary>How long Slack may take to answer.</summary>
    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(10);

    public Task<SlackReply<SlackTokenAnswer>> AskAboutTokenAsync(string token, CancellationToken cancellationToken) =>
        AskAsync<SlackTokenAnswer>(new SlackRequest(TOKEN_TEST, new FormUrlEncodedContent([]), token), cancellationToken);

    public Task<SlackReply<SlackSignInTokens>> RedeemAsync(SlackCode code, CancellationToken cancellationToken) =>
        AskAsync<SlackSignInTokens>(new SlackRequest(SIGN_IN_TOKEN, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.AuthorizationCode,
            [OpenIdConnectParameterNames.Code] = code.Code,
            [OpenIdConnectParameterNames.RedirectUri] = code.ReturnAddress,
            [OpenIdConnectParameterNames.ClientId] = code.App.ClientId,
            [OpenIdConnectParameterNames.ClientSecret] = code.App.Secret,
        })), cancellationToken);

    public Task<SlackReply<SlackChannelsAnswer>> ReadChannelsAsync(string token, SlackPage page, CancellationToken cancellationToken) =>
        AskAsync<SlackChannelsAnswer>(new SlackRequest(LIST_CHANNELS, PageForm(page, (CHANNEL_TYPES, PUBLIC_AND_PRIVATE), (WITHOUT_ARCHIVED, YES)), token), cancellationToken);

    public Task<SlackReply<SlackChannelAnswer>> ReadChannelAsync(string token, string channelId, CancellationToken cancellationToken) =>
        AskAsync<SlackChannelAnswer>(new SlackRequest(FIND_CHANNEL, new FormUrlEncodedContent(new Dictionary<string, string> { [CHANNEL] = channelId }), token), cancellationToken);

    public Task<SlackReply<SlackMembersAnswer>> ReadMembersAsync(string token, SlackPage page, CancellationToken cancellationToken) =>
        AskAsync<SlackMembersAnswer>(new SlackRequest(LIST_MEMBERS, PageForm(page), token), cancellationToken);

    public Task<SlackReply<SlackMessagesAnswer>> ReadMessagesAsync(string token, SlackPage page, CancellationToken cancellationToken) =>
        AskAsync<SlackMessagesAnswer>(new SlackRequest(LIST_MESSAGES, PageForm(page), token), cancellationToken);

    public Task<SlackReply<SlackAccountsAnswer>> ReadAccountsAsync(string token, SlackPage page, CancellationToken cancellationToken) =>
        AskAsync<SlackAccountsAnswer>(new SlackRequest(LIST_ACCOUNTS, PageForm(page), token), cancellationToken);

    public Task<SlackReply<SlackAccountAnswer>> ReadAccountAsync(string token, string accountId, CancellationToken cancellationToken) =>
        AskAsync<SlackAccountAnswer>(new SlackRequest(FIND_ACCOUNT, new FormUrlEncodedContent(new Dictionary<string, string> { [USER] = accountId }), token), cancellationToken);

    public Task<SlackReply<SlackAnswer>> PostAsync(string token, SlackPost post, CancellationToken cancellationToken) =>
        AskAsync<SlackAnswer>(new SlackRequest(POST_MESSAGE, JsonContent.Create(new Message(post.ReceiverId, post.Text) { Blocks = post.Table is null ? null : [.. post.Opening.Select(SectionBlock.Of), TableBlock.Of(post.Table)] }), token), cancellationToken);

    private static FormUrlEncodedContent PageForm(SlackPage page, params (string Name, string Value)[] more)
    {
        Dictionary<string, string> form = more.ToDictionary(field => field.Name, field => field.Value);
        form[LIMIT] = PAGE_SIZE.ToInvariantString();
        if (page.ChannelId is { } channelId)
            form[CHANNEL] = channelId;
        if (page.Cursor is { } cursor)
            form[CURSOR] = cursor;
        if (page.Since is { } since)
            (form[FROM], form[WITH_FIRST_MOMENT]) = ($"{since.ToUnixTimeSeconds().ToInvariantString()}.000000", YES);

        return new FormUrlEncodedContent(form);
    }

    private async Task<SlackReply<TAnswer>> AskAsync<TAnswer>(SlackRequest asked, CancellationToken cancellationToken)
        where TAnswer : SlackAnswer
    {
        using HttpRequestMessage request = new(HttpMethod.Post, API + asked.Method);
        request.Content = asked.Content;
        if (asked.Token is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue(BEARER_SCHEME, token);

        using CancellationTokenSource timeout = new(TIMEOUT, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using HttpResponseMessage response = await clients.CreateClient(HTTP_CLIENT_NAME).SendAsync(request, stop.Token);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError)
                return Troubled<TAnswer>(asked.Method, new SendingTrouble($"status {(int)response.StatusCode}", response.Headers.RetryAfter.PauseFrom(clock.GetUtcNow())));

            TAnswer? answer = await response.Content.ReadFromJsonAsync<TAnswer>(stop.Token);
            if (answer is null or { IsOk: false, Error: null })
                return Troubled<TAnswer>(asked.Method, new SendingTrouble($"no answer with status {(int)response.StatusCode}"));

            return answer is { IsOk: false, Error: { } error } && SlackErrors.PASSING.Contains(error)
                ? Troubled<TAnswer>(asked.Method, new SendingTrouble(error, response.Headers.RetryAfter.PauseFrom(clock.GetUtcNow())))
                : new SlackReply<TAnswer>(answer) { Permissions = PermissionsIn(response) };
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return Troubled<TAnswer>(asked.Method, new SendingTrouble(exception.Message));
        }
    }

    private static IReadOnlyList<string>? PermissionsIn(HttpResponseMessage response) =>
        response.Headers.TryGetValues(PERMISSIONS_HEADER, out IEnumerable<string>? values)
            ? values.SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)).ToList()
            : null;

    private SlackReply<TAnswer> Troubled<TAnswer>(string method, SendingTrouble trouble)
        where TAnswer : SlackAnswer
    {
        logger.LogWarning("Slack gave no answer to {Method}. Reason={Reason} RetryAfter={RetryAfter}", method, trouble.Reason, trouble.RetryAfter);
        return new SlackReply<TAnswer>(null, trouble);
    }

    // ReSharper disable NotAccessedPositionalProperty.Local, UnusedAutoPropertyAccessor.Local, UnusedMember.Local -- Slack reads these, not this code.
    private sealed record Message([property: JsonPropertyName("channel")] string Channel, [property: JsonPropertyName("text")] string Text)
    {
        [JsonPropertyName("unfurl_links")] public bool HasLinkPreviews => false;

        [JsonPropertyName("unfurl_media")] public bool HasMediaPreviews => false;

        [JsonPropertyName("mrkdwn")] public bool HasMarkup => false;

        [JsonPropertyName("blocks"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<object>? Blocks { get; init; }
    }

    private sealed record SectionBlock([property: JsonPropertyName("text")] SectionText Text)
    {
        [JsonPropertyName("type")] public string Type => "section";

        public static SectionBlock Of(string text) => new(new SectionText(text));
    }

    private sealed record SectionText([property: JsonPropertyName("text")] string Text)
    {
        [JsonPropertyName("type")] public string Type => "mrkdwn";
    }
    // ReSharper restore NotAccessedPositionalProperty.Local, UnusedAutoPropertyAccessor.Local, UnusedMember.Local

    /// <summary>A request to the method of the Web API named <paramref name="Method" />, with a token when it takes one.</summary>
    private sealed record SlackRequest(string Method, HttpContent Content, string? Token = null);

    // ReSharper disable NotAccessedPositionalProperty.Local, UnusedMember.Local -- Slack reads these, not this code.
    private sealed record TableBlock([property: JsonPropertyName("rows")] IReadOnlyList<IReadOnlyList<TableCell>> Rows)
    {
        [JsonPropertyName("type")] public string Type => "table";

        public static TableBlock Of(SlackTable table) => new(table.Rows.Select(IReadOnlyList<TableCell> (row) => row.Select(text => new TableCell(text)).ToList()).ToList());
    }

    private sealed record TableCell([property: JsonPropertyName("text")] string Text)
    {
        [JsonPropertyName("type")] public string Type => "raw_text";
    }
    // ReSharper restore NotAccessedPositionalProperty.Local, UnusedMember.Local
}
