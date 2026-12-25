using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    public Task<SlackReply<SlackAnswer>> PostAsync(string token, SlackPost post, CancellationToken cancellationToken) =>
        AskAsync<SlackAnswer>(new SlackRequest(POST_MESSAGE, JsonContent.Create(new Message(post.SlackUserId, post.Text)), token), cancellationToken);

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
                : new SlackReply<TAnswer>(answer);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return Troubled<TAnswer>(asked.Method, new SendingTrouble(exception.Message));
        }
    }

    private SlackReply<TAnswer> Troubled<TAnswer>(string method, SendingTrouble trouble)
        where TAnswer : SlackAnswer
    {
        logger.LogWarning("Slack gave no answer to {Method}. Reason={Reason} RetryAfter={RetryAfter}", method, trouble.Reason, trouble.RetryAfter);
        return new SlackReply<TAnswer>(null, trouble);
    }

    // ReSharper disable NotAccessedPositionalProperty.Local, UnusedMember.Local -- Slack reads these, not this code.
    private sealed record Message([property: JsonPropertyName("channel")] string Channel, [property: JsonPropertyName("text")] string Text)
    {
        [JsonPropertyName("unfurl_links")] public bool HasLinkPreviews => false;

        [JsonPropertyName("unfurl_media")] public bool HasMediaPreviews => false;

        [JsonPropertyName("mrkdwn")] public bool HasMarkup => false;
    }
    // ReSharper restore NotAccessedPositionalProperty.Local, UnusedMember.Local

    /// <summary>A request to the method of the Web API named <paramref name="Method" />, with a token when it takes one.</summary>
    private sealed record SlackRequest(string Method, HttpContent Content, string? Token = null);
}
