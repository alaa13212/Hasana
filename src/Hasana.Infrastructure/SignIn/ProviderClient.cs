using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Talks OpenID Connect to the sign-in provider: reads its configuration, redeems authorization codes and refresh tokens, and reads user info.</summary>
internal sealed class ProviderClient(IHttpClientFactory httpClients, TimeProvider clock, ILogger<ProviderClient> logger) : IProviderClient
{
    /// <summary>The name of the <see cref="HttpClient" /> that reaches the provider.</summary>
    public const string HTTP_CLIENT_NAME = "SignInProvider";

    private const string DISCOVERY_PATH = "/.well-known/openid-configuration";
    private const string REFRESH_TOKEN_GRANT = "refresh_token";
    private const string SCOPES = "openid email profile";
    private const string OFFLINE_ACCESS_SCOPE = "offline_access";
    private const string GROUPS_SCOPE = "groups";
    private const string GROUPS_CLAIM = "groups";
    private const string NONCE_CLAIM = "nonce";
    private const string EMAIL_CLAIM = "email";
    private const string EMAIL_VERIFIED_CLAIM = "email_verified";
    private const string NAME_CLAIM = "name";
    private const string PICTURE_CLAIM = "picture";
    private const string BEARER_SCHEME = "Bearer";
    private const string CODE_CHALLENGE_PARAMETER = "code_challenge";
    private const string CODE_CHALLENGE_METHOD_PARAMETER = "code_challenge_method";
    private const string CODE_CHALLENGE_METHOD = "S256";
    private const string CODE_VERIFIER_PARAMETER = "code_verifier";
    private const string ACCESS_TYPE_PARAMETER = "access_type";
    private const string OFFLINE_ACCESS_TYPE = "offline";
    private const string BASIC_SCHEME = "Basic";
    private const string INVALID_CLIENT = "invalid_client";
    private const string UNAUTHORIZED_CLIENT = "unauthorized_client";

    /// <summary>The issuer Google's configuration states.</summary>
    private const string GOOGLE_ISSUER = "https://accounts.google.com";

    /// <summary>The code Microsoft Entra ID gives for an app that is not in the directory.</summary>
    private const int ENTRA_UNKNOWN_APP = 700016;

    /// <summary>The code Microsoft Entra ID gives for an app that is disabled.</summary>
    private const int ENTRA_DISABLED_APP = 7000112;

    /// <summary>What follows the client id in the scope Microsoft Entra ID asks of a client that signs in as itself.</summary>
    private const string OWN_SCOPE_SUFFIX = "/.default";

    /// <summary>How long the provider may take to answer one request before it counts as unreachable.</summary>
    public static readonly TimeSpan ANSWER_TIMEOUT = TimeSpan.FromSeconds(10);

    /// <summary>What asks Google for a refresh token at every sign-in, on its consent screen.</summary>
    private static readonly (string, string)[] GOOGLE_REFRESH_TOKEN_REQUEST =
    [
        (ACCESS_TYPE_PARAMETER, OFFLINE_ACCESS_TYPE),
        (OpenIdConnectParameterNames.Prompt, OpenIdConnectPrompt.Consent),
    ];

    private HttpClient Http => httpClients.CreateClient(HTTP_CLIENT_NAME);

    /// <summary>Whether <paramref name="configuration" /> lists the refresh token grant or the scope that asks for a refresh token.</summary>
    public static bool OffersRefreshTokens(OpenIdConnectConfiguration configuration) =>
        configuration.GrantTypesSupported.Contains(REFRESH_TOKEN_GRANT) || configuration.ScopesSupported.Contains(OFFLINE_ACCESS_SCOPE);

    /// <summary>The address that sends a browser to <paramref name="provider" /> to sign in for <paramref name="ticket" />.</summary>
    public static string AuthorizeAddress(OpenedProvider provider, ProviderSignInTicket ticket)
    {
        OpenIdConnectConfiguration configuration = provider.Configuration;
        string scopes = string.Join(' ', new[] { SCOPES, OFFLINE_ACCESS_SCOPE, GROUPS_SCOPE }.Where(scope => scope == SCOPES || configuration.ScopesSupported.Contains(scope)));
        string challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(ticket.CodeVerifier)));
        (string, string)[] refreshTokenRequest = configuration.Issuer == GOOGLE_ISSUER ? GOOGLE_REFRESH_TOKEN_REQUEST : [];
        return QueryStrings.Append(configuration.AuthorizationEndpoint,
        [
            (OpenIdConnectParameterNames.ResponseType, OpenIdConnectResponseType.Code),
            (OpenIdConnectParameterNames.ClientId, provider.ClientId),
            (OpenIdConnectParameterNames.RedirectUri, ticket.CallbackAddress),
            (OpenIdConnectParameterNames.Scope, scopes),
            (OpenIdConnectParameterNames.State, ticket.State),
            (OpenIdConnectParameterNames.Nonce, ticket.Nonce),
            (CODE_CHALLENGE_PARAMETER, challenge),
            (CODE_CHALLENGE_METHOD_PARAMETER, CODE_CHALLENGE_METHOD),
            .. refreshTokenRequest,
        ]);
    }

    /// <summary>
    ///     Reads the configuration and signing keys of the provider at <paramref name="issuer" />; refuses with
    ///     <see cref="Refusal.ProviderUnreachable" /> when they cannot be read, name another issuer or give no https token endpoint, as a <see cref="ProviderFailingException" />
    ///     when there is no answer, a gateway says there is none, nothing is at the address, it redirects, another issuer is named, or there is no https token endpoint.
    /// </summary>
    public async Task<OpenIdConnectConfiguration> DiscoverAsync(string issuer, CancellationToken cancellationToken)
    {
        string expected = issuer.Trim().TrimEnd('/');
        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await OpenIdConnectConfigurationRetriever.GetAsync(
                expected + DISCOVERY_PATH, new HttpDocumentRetriever(Http) { RequireHttps = true }, cancellationToken).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Sign-in provider configuration unreadable at Issuer={Issuer} Reason={Reason}", expected, exception.AsLogText());
            throw ShowsNoProvider(exception) ? new ProviderFailingException(Refusal.ProviderUnreachable) : new RefusedException(Refusal.ProviderUnreachable);
        }

        if (configuration.Issuer?.TrimEnd('/') != expected)
        {
            logger.LogWarning("Sign-in provider at Issuer={Issuer} states another issuer, StatedIssuer={StatedIssuer}", expected, configuration.Issuer.AsLogText());
            throw string.IsNullOrEmpty(configuration.Issuer) ? new RefusedException(Refusal.ProviderUnreachable) : new ProviderFailingException(Refusal.ProviderUnreachable);
        }

        if (configuration.TokenEndpoint.AsHttpsAddress() is not null)
            return configuration;

        logger.LogWarning("Sign-in provider at Issuer={Issuer} states no https token endpoint, TokenEndpoint={TokenEndpoint}", expected, configuration.TokenEndpoint.AsLogText());
        throw new ProviderFailingException(Refusal.ProviderUnreachable);
    }

    /// <summary>
    ///     Redeems <paramref name="answer" />'s code at <paramref name="provider" /> and checks the ID token it returns;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when either fails.
    /// </summary>
    public async Task<ProviderIdentity> RedeemAsync(OpenedProvider provider, ProviderAnswer answer, CancellationToken cancellationToken)
    {
        TokenResponse tokens = await RequestTokensAsync(provider, new Dictionary<string, string>
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.AuthorizationCode,
            [OpenIdConnectParameterNames.Code] = answer.Code,
            [OpenIdConnectParameterNames.RedirectUri] = answer.Ticket.CallbackAddress,
            [CODE_VERIFIER_PARAMETER] = answer.Ticket.CodeVerifier,
        }, cancellationToken);
        if (tokens.IdToken is not { } idToken)
        {
            logger.LogWarning("Sign-in provider sent no ID token for Issuer={Issuer}", provider.Configuration.Issuer);
            throw new RefusedException(Refusal.ProviderSignInFailed);
        }

        JsonWebToken token = await CheckAsync(provider, idToken);
        if (!token.TryGetPayloadValue(NONCE_CLAIM, out string? nonce) || nonce != answer.Ticket.Nonce)
        {
            logger.LogWarning("Sign-in provider ID token has the wrong nonce for Issuer={Issuer}", provider.Configuration.Issuer);
            throw new RefusedException(Refusal.ProviderSignInFailed);
        }

        return IdentityOf(token, tokens);
    }

    /// <summary>
    ///     Trades <paramref name="refreshToken" /> at <paramref name="provider" />; refuses with
    ///     <see cref="Refusal.ProviderSignInFailed" /> when the provider no longer honours the token.
    /// </summary>
    public async Task<ProviderRefresh> RefreshAsync(OpenedProvider provider, string refreshToken, CancellationToken cancellationToken)
    {
        TokenResponse tokens = await RequestTokensAsync(provider, new Dictionary<string, string>
        {
            [OpenIdConnectParameterNames.GrantType] = REFRESH_TOKEN_GRANT,
            [OpenIdConnectParameterNames.RefreshToken] = refreshToken,
        }, cancellationToken);
        return new ProviderRefresh(tokens.RefreshToken ?? refreshToken, tokens.IdToken);
    }

    /// <summary>
    ///     Who <paramref name="refresh" />'s ID token names, checked as at a sign-in except for the nonce, or null when it has none;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when a check fails.
    /// </summary>
    public async Task<ProviderIdentity?> IdentifyAsync(OpenedProvider provider, ProviderRefresh refresh) =>
        refresh.IdToken is { } idToken ? IdentityOf(await CheckAsync(provider, idToken), new TokenResponse(idToken, refresh.RefreshToken, null)) : null;

    /// <summary>The address <paramref name="userInfo" /> gives for the account's picture; null when it refuses the access token, is of another account or names none.</summary>
    public async Task<string?> ReadPictureAddressAsync(ProviderUserInfo userInfo, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, userInfo.Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue(BEARER_SCHEME, userInfo.AccessToken);
        using HttpResponseMessage response = await Http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        UserInfoResponse? answer = JsonSerializer.Deserialize<UserInfoResponse>(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        return answer?.Subject == userInfo.Subject ? answer.Picture : null;
    }

    /// <summary>
    ///     Whether <paramref name="provider" />'s token endpoint answers and takes Hasana's client id and secret, tried without a person signing in.
    ///     An answer that settles neither counts as taken.
    /// </summary>
    public async Task<bool> TakesClientAsync(OpenedProvider provider, CancellationToken cancellationToken)
    {
        Dictionary<string, string> madeUpCode = new()
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.AuthorizationCode,
            [OpenIdConnectParameterNames.Code] = RandomTokens.Create(),
            [CODE_VERIFIER_PARAMETER] = RandomTokens.Create(),
        };
        Dictionary<string, string> ownSignIn = new()
        {
            [OpenIdConnectParameterNames.GrantType] = OpenIdConnectGrantTypes.ClientCredentials,
            [OpenIdConnectParameterNames.Scope] = provider.ClientId + OWN_SCOPE_SUFFIX,
        };
        OpenedProvider withWrongSecret = new(provider.Provider, provider.Configuration, RandomTokens.Create());
        try
        {
            bool isRefused = (await AskForRefusalAsync(provider, madeUpCode, cancellationToken)).IsOfClient;
            if (!isRefused)
            {
                TokenRefusal own = await AskForRefusalAsync(provider, ownSignIn, cancellationToken);
                isRefused = own.IsOfEntraApp || (own.Error == INVALID_CLIENT && !(await AskForRefusalAsync(withWrongSecret, madeUpCode, cancellationToken)).IsOfClient);
            }

            if (isRefused)
                logger.LogWarning("Sign-in provider refuses Hasana's client id or secret for Issuer={Issuer}", provider.Configuration.Issuer);

            return !isRefused;
        }
        catch (Exception exception) when (IsNoAnswer(exception, cancellationToken))
        {
            logger.LogWarning("Sign-in provider token endpoint does not answer for Issuer={Issuer} Reason={Reason}", provider.Configuration.Issuer, exception.AsLogText());
            return false;
        }
    }

    /// <summary>
    ///     <paramref name="idToken" /> with its issuer, audience, signature, time, subject and time of issue checked for <paramref name="provider" />;
    ///     refuses with <see cref="Refusal.ProviderSignInFailed" /> when one fails.
    /// </summary>
    private async Task<JsonWebToken> CheckAsync(OpenedProvider provider, string idToken)
    {
        TokenValidationResult result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuer = provider.Configuration.Issuer,
            ValidAudience = provider.ClientId,
            IssuerSigningKeys = provider.Configuration.SigningKeys,
            LifetimeValidator = (notBefore, expires, _, parameters) => IsNowWithin(notBefore - parameters.ClockSkew, expires + parameters.ClockSkew),
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token)
        {
            logger.LogWarning("Sign-in provider ID token failed its checks for Issuer={Issuer} Reason={Reason}", provider.Configuration.Issuer, result.Exception.AsLogText());
            throw new RefusedException(Refusal.ProviderSignInFailed);
        }

        if (!string.IsNullOrEmpty(token.Subject) && token.IssuedAt != DateTime.MinValue)
            return token;

        logger.LogWarning("Sign-in provider ID token has no subject or no time of issue for Issuer={Issuer}", provider.Configuration.Issuer);
        throw new RefusedException(Refusal.ProviderSignInFailed);
    }

    /// <summary>Whether now is at or after <paramref name="from" />, when there is one, and before <paramref name="until" />.</summary>
    private bool IsNowWithin(DateTime? from, DateTime? until)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return (from is null || from <= now) && until is { } end && now < end;
    }

    private static ProviderIdentity IdentityOf(JsonWebToken token, TokenResponse tokens) =>
        new(token.Subject, PayloadText(token, EMAIL_CLAIM), IsEmailVerified(token), PayloadText(token, NAME_CLAIM), tokens.RefreshToken, GroupsOf(token),
            new DateTimeOffset(token.IssuedAt, TimeSpan.Zero), PayloadText(token, PICTURE_CLAIM), tokens.AccessToken);

    private static string? PayloadText(JsonWebToken token, string claim) =>
        token.TryGetPayloadValue(claim, out string? value) ? value : null;

    /// <summary>The groups the token's <c>groups</c> claim names, sent as a list or as one text; null when the token has no such claim.</summary>
    private static string[]? GroupsOf(JsonWebToken token)
    {
        if (token.TryGetPayloadValue(GROUPS_CLAIM, out string[]? groups) && groups is not null)
            return groups.Where(group => !string.IsNullOrWhiteSpace(group)).ToArray();

        return PayloadText(token, GROUPS_CLAIM) is { Length: > 0 } single ? [single] : null;
    }

    /// <summary>Whether the token's <c>email_verified</c> claim is true, sent as a JSON Boolean or as the text "true"; null when the token has no such claim.</summary>
    private static bool? IsEmailVerified(JsonWebToken token)
    {
        if (token.TryGetPayloadValue(EMAIL_VERIFIED_CLAIM, out bool isVerified))
            return isVerified;

        return PayloadText(token, EMAIL_VERIFIED_CLAIM) is { } text ? string.Equals(text, bool.TrueString, StringComparison.OrdinalIgnoreCase) : null;
    }

    /// <summary>The token endpoint's answer to <paramref name="form" />, which names nobody; throws as for no answer when a gateway says the provider is out of reach or the endpoint redirects.</summary>
    private async Task<TokenRefusal> AskForRefusalAsync(OpenedProvider provider, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = TokenRequest(provider, form);
        using HttpResponseMessage response = await Http.SendAsync(request, cancellationToken);
        if (IsOutOfReach(response.StatusCode))
            response.EnsureSuccessStatusCode();

        try
        {
            TokenError? error = JsonSerializer.Deserialize<TokenError>(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            return new TokenRefusal(response.StatusCode, error?.Error, error?.EntraCodes);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new TokenRefusal(response.StatusCode, null, null);
        }
    }

    private static HttpRequestMessage TokenRequest(OpenedProvider provider, Dictionary<string, string> form)
    {
        string credentials = $"{Uri.EscapeDataString(provider.ClientId)}:{Uri.EscapeDataString(provider.ClientSecret)}";
        return new HttpRequestMessage(HttpMethod.Post, provider.Configuration.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form),
            Headers = { Authorization = new AuthenticationHeaderValue(BASIC_SCHEME, Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials))) },
        };
    }

    /// <summary>Whether <paramref name="status" /> is a gateway's word that what is behind it is out of reach, or a redirect to another address.</summary>
    private static bool IsOutOfReach(HttpStatusCode status) =>
        status.IsRedirect() || status is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    /// <summary>Whether <paramref name="exception" />, from reading a configuration, says that no provider answers at its address.</summary>
    private static bool ShowsNoProvider(Exception exception)
    {
        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause.Data[HttpDocumentRetriever.StatusCode] is HttpStatusCode status)
                return status == HttpStatusCode.NotFound || IsOutOfReach(status);
            if (IsNoAnswer(cause, CancellationToken.None))
                return true;
        }

        return false;
    }

    /// <summary>Whether <paramref name="exception" /> says that the provider could not be reached or took too long.</summary>
    private static bool IsNoAnswer(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private async Task<TokenResponse> RequestTokensAsync(OpenedProvider provider, Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = TokenRequest(provider, form);
        try
        {
            using HttpResponseMessage response = await Http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode && await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken) is { } tokens)
                return tokens;

            logger.LogWarning("Sign-in provider refused the token request with Status={Status} for Issuer={Issuer}", (int)response.StatusCode, provider.Configuration.Issuer);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException || IsNoAnswer(exception, cancellationToken))
        {
            logger.LogWarning("Sign-in provider token endpoint unreachable for Issuer={Issuer} Reason={Reason}", provider.Configuration.Issuer, exception.AsLogText());
        }

        throw new RefusedException(Refusal.ProviderSignInFailed);
    }

    /// <summary>The part of a token endpoint's refusal Hasana reads.</summary>
    private sealed record TokenError(
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("error_codes")] int[]? EntraCodes);

    /// <summary>How a token endpoint answered a request that names nobody.</summary>
    private readonly record struct TokenRefusal(HttpStatusCode Status, string? Error, int[]? EntraCodes)
    {
        /// <summary>Whether Microsoft Entra ID does not know Hasana's app or has it disabled.</summary>
        public bool IsOfEntraApp => Error == UNAUTHORIZED_CLIENT && EntraCodes is not null && (EntraCodes.Contains(ENTRA_UNKNOWN_APP) || EntraCodes.Contains(ENTRA_DISABLED_APP));

        /// <summary>Whether it is the client that was refused, not the request.</summary>
        public bool IsOfClient => Status == HttpStatusCode.Unauthorized || Error is INVALID_CLIENT or UNAUTHORIZED_CLIENT;
    }

    /// <summary>The part of a token endpoint's answer Hasana reads.</summary>
    private sealed record TokenResponse(
        [property: JsonPropertyName("id_token")] string? IdToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("access_token")] string? AccessToken);

    /// <summary>The part of the user info Hasana reads.</summary>
    private sealed record UserInfoResponse(
        [property: JsonPropertyName("sub")] string? Subject,
        [property: JsonPropertyName("picture")] string? Picture);
}
