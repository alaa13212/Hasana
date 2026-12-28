using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     An OpenID Connect provider answering Hasana's HTTP calls in-process: configuration, signing keys and the token
///     endpoint, with a browser's sign-in at it played by <see cref="SignIn" />.
/// </summary>
public sealed class FakeSignInProvider(Func<TimeProvider> clock) : HttpMessageHandler
{
    public const string ISSUER = "https://login.alnoor.example";

    /// <summary>The issuer the provider states while it <see cref="IsGoogle" />.</summary>
    public const string GOOGLE_ISSUER = "https://accounts.google.com";

    public const string CLIENT_ID = "hasana";
    public const string CLIENT_SECRET = "s3cret-the-provider-gave-hasana";

    public const string ACCESS_TOKEN = "fake-access-token";
    private const string USER_INFO_PATH = "/userinfo";
    private const string CONFIGURATION_PATH = "/.well-known/openid-configuration";

    private static readonly TimeSpan TOKEN_LIFETIME = TimeSpan.FromMinutes(5);
    private static readonly RsaSecurityKey SIGNING_KEY = new(RSA.Create(2048)) { KeyId = "fake-key" };

    private readonly ConcurrentDictionary<string, Grant> _grants = new();
    private readonly ConcurrentDictionary<string, string> _refreshTokens = new();
    private readonly ConcurrentDictionary<string, bool> _consented = new();
    private int _configurationCount;
    private int _refreshCount;
    private int _requestCount;

    /// <summary>Whether the provider offers the refresh token grant in its configuration.</summary>
    public bool HasRefreshTokens { get; set; } = true;

    /// <summary>Whether sign-ins bring no refresh token whatever the configuration says.</summary>
    public bool ShouldWithholdRefreshTokens { get; set; }

    /// <summary>Whether the provider states Google's issuer and gives a refresh token only for offline access, at an account's first sign-in or with the consent screen.</summary>
    public bool IsGoogle { get; set; }

    /// <summary>Whether the configuration lists the offline access scope and no grants, and only that scope brings a refresh token, as with Microsoft Entra ID.</summary>
    public bool IsEntra { get; set; }

    /// <summary>Whether the provider answers nothing, as when it is down.</summary>
    public bool IsDown { get; set; }

    /// <summary>Whether the provider refuses Hasana's client secret, as when it expired there.</summary>
    public bool IsClientRefused { get; set; }

    /// <summary>Whether the token endpoint reads an authorization code before it checks the client, as Microsoft Entra ID does.</summary>
    public bool IsCodeReadFirst { get; set; }

    /// <summary>Whether the provider answers <c>invalid_client</c> to a client that may not sign in as itself, though its secret is right.</summary>
    public bool IsOwnSignInRefused { get; set; }

    /// <summary>Whether the token endpoint refuses the callback address before it checks the client, as Google does for a host outside the public top-level domains.</summary>
    public bool IsCallbackRefused { get; set; }

    /// <summary>The token endpoint the configuration names, or null for none.</summary>
    public string? TokenEndpoint { get; set; } = $"{ISSUER}/token";

    /// <summary>What the configuration address answers in place of the configuration, or null for that.</summary>
    public Func<HttpResponseMessage>? AnswerConfiguration { get; set; }

    /// <summary>What the token endpoint answers in place of its own answer, given the grant type asked for; null, or an answer of null, for its own.</summary>
    public Func<string, HttpResponseMessage?>? AnswerTokens { get; set; }

    /// <summary>The account the ID token of a refresh answer names, or null when a refresh answers no ID token.</summary>
    public ProviderAccount? RefreshedAccount { get; set; }

    /// <summary>Changes the ID token of a sign-in before it is signed.</summary>
    public Action<SecurityTokenDescriptor>? ChangeIdToken { get; set; }

    /// <summary>What the user info endpoint answers to an access token; null for a provider without one.</summary>
    public object? UserInfo { get; set; }

    /// <summary>Changes the ID token of a refresh answer before it is signed.</summary>
    public Action<SecurityTokenDescriptor>? ChangeRefreshedIdToken { get; set; }

    /// <summary>What happens while Hasana waits for the provider's configuration, or null for nothing.</summary>
    public Func<Task>? WhileConfigurationIsRead { get; set; }

    /// <summary>What happens between the provider making its answer at the token endpoint and Hasana getting it, or null for nothing.</summary>
    public Func<Task>? WhileTokensAreSent { get; set; }

    /// <summary>The email_verified claim as the provider writes it, for providers that send it as text.</summary>
    public bool ShouldSendEmailVerifiedAsText { get; set; }

    /// <summary>How many times Hasana has traded a refresh token for a fresh one.</summary>
    public int RefreshCount => _refreshCount;

    /// <summary>How many times Hasana has asked for the configuration.</summary>
    public int ConfigurationCount => _configurationCount;

    /// <summary>How many requests of any kind Hasana has sent.</summary>
    public int RequestCount => _requestCount;

    private string StatedIssuer => IsGoogle ? GOOGLE_ISSUER : ISSUER;

    /// <summary>An OAuth refusal that names <paramref name="error" />.</summary>
    public static HttpResponseMessage Refusal(HttpStatusCode status, string error) => new(status) { Content = JsonContent.Create(new { error }) };

    /// <summary>The refusal Microsoft Entra ID gives an app for the reason <paramref name="code" /> stands for.</summary>
    public static HttpResponseMessage EntraRefusal(int code) =>
        new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = "unauthorized_client", error_codes = new[] { code } }) };

    /// <summary>Ends every grant the account with <paramref name="subject" /> gave Hasana, as removing its access at the provider does.</summary>
    public void Revoke(string subject)
    {
        foreach (string token in _refreshTokens.Where(pair => pair.Value == subject).Select(pair => pair.Key).ToList())
            _refreshTokens.TryRemove(token, out _);
    }

    /// <summary>
    ///     Plays <paramref name="account" /> signing in at the address Hasana sent the browser to, and returns what the
    ///     provider sends the browser back to Hasana with.
    /// </summary>
    public ProviderSignInFinish SignIn(string authorizeAddress, ProviderAccount account)
    {
        Uri address = new(authorizeAddress);
        Assert.Equal($"{ISSUER}/authorize", address.GetLeftPart(UriPartial.Path));
        Dictionary<string, StringValues> query = QueryHelpers.ParseQuery(address.Query);
        Assert.Equal(CLIENT_ID, query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        string code = Guid.NewGuid().ToString("N");
        _grants[code] = new Grant(account, query["nonce"]!, query["redirect_uri"]!, query["code_challenge"]!, ShouldGiveRefreshToken(query, account));
        return new ProviderSignInFinish { Code = code, State = query["state"] };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);
        if (request.RequestUri!.AbsolutePath == CONFIGURATION_PATH)
            Interlocked.Increment(ref _configurationCount);
        if (IsDown)
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        return request.RequestUri.AbsolutePath switch
        {
            CONFIGURATION_PATH => await ConfigurationAsync(cancellationToken),
            "/jwks" => Json(new { keys = new[] { JsonWebKeyConverter.ConvertFromRSASecurityKey(SIGNING_KEY) } }),
            "/token" => await SendTokensAsync(request, cancellationToken),
            USER_INFO_PATH => AnswerUserInfo(request),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private static string ChallengeOf(string verifier) => Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    /// <summary>Lets <paramref name="happening" /> happen, unless Hasana stops waiting first.</summary>
    private static Task HappenAsync(Func<Task>? happening, CancellationToken cancellationToken) => happening?.Invoke().WaitAsync(cancellationToken) ?? Task.CompletedTask;

    private async Task<HttpResponseMessage> ConfigurationAsync(CancellationToken cancellationToken)
    {
        await HappenAsync(WhileConfigurationIsRead, cancellationToken);
        return AnswerConfiguration?.Invoke() ?? Json(Configuration());
    }

    /// <summary>Whether a sign-in of <paramref name="account" /> with <paramref name="query" /> brings a refresh token.</summary>
    private bool ShouldGiveRefreshToken(Dictionary<string, StringValues> query, ProviderAccount account)
    {
        if (!HasRefreshTokens || ShouldWithholdRefreshTokens)
            return false;
        if (IsEntra)
            return query["scope"].ToString().Split(' ').Contains("offline_access");

        return !IsGoogle || (query["access_type"] == "offline" && (_consented.TryAdd(account.Subject, true) || query["prompt"] == "consent"));
    }

    private string[] Scopes()
    {
        string[] scopes = ["openid", "email", "profile"];
        if (IsGoogle)
            return scopes;

        return [.. scopes, IsEntra ? "offline_access" : "groups"];
    }

    private object Configuration() => new
    {
        issuer = StatedIssuer,
        authorization_endpoint = $"{ISSUER}/authorize",
        token_endpoint = TokenEndpoint,
        jwks_uri = $"{ISSUER}/jwks",
        userinfo_endpoint = UserInfo is null ? null : ISSUER + USER_INFO_PATH,
        response_types_supported = new[] { "code" },
        subject_types_supported = new[] { "public" },
        id_token_signing_alg_values_supported = new[] { "RS256" },
        scopes_supported = Scopes(),
        grant_types_supported = IsEntra ? null : HasRefreshTokens ? new[] { "authorization_code", "refresh_token" } : new[] { "authorization_code" },
    };

    private async Task<HttpResponseMessage> SendTokensAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage answer = await TokenAsync(request, cancellationToken);
        await HappenAsync(WhileTokensAreSent, cancellationToken);
        return answer;
    }

    private async Task<HttpResponseMessage> TokenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Dictionary<string, StringValues> form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        if (AnswerTokens?.Invoke(form["grant_type"]!) is { } answer)
            return answer;
        if (form["grant_type"] == "refresh_token")
            return Refresh(request, form["refresh_token"]!);

        bool isHasana = !IsClientRefused && IsHasana(request.Headers.Authorization);
        if (form["grant_type"] == "client_credentials")
            return isHasana && !IsOwnSignInRefused ? Refusal(HttpStatusCode.BadRequest, "unauthorized_client") : Refusal(HttpStatusCode.Unauthorized, "invalid_client");

        if (IsCallbackRefused && form.ContainsKey("redirect_uri"))
            return Refusal(HttpStatusCode.BadRequest, "invalid_request");
        if (!isHasana && !IsCodeReadFirst)
            return Refusal(HttpStatusCode.Unauthorized, "invalid_client");
        if (!_grants.TryRemove(form["code"]!, out Grant? grant) || grant.RedirectUri != form["redirect_uri"] || grant.CodeChallenge != ChallengeOf(form["code_verifier"]!))
            return Refusal(HttpStatusCode.BadRequest, "invalid_grant");
        if (!isHasana)
            return Refusal(HttpStatusCode.Unauthorized, "invalid_client");

        return Json(new
        {
            access_token = ACCESS_TOKEN,
            token_type = "Bearer",
            expires_in = 300,
            id_token = IdTokenOf(grant.Account, token =>
            {
                token.Claims["nonce"] = grant.Nonce;
                ChangeIdToken?.Invoke(token);
            }),
            refresh_token = grant.HasRefreshToken ? IssueRefreshToken(grant.Account.Subject) : null,
        });
    }

    /// <summary>A signed ID token that names <paramref name="account" />, changed by <paramref name="change" /> before it is signed.</summary>
    private string IdTokenOf(ProviderAccount account, Action<SecurityTokenDescriptor>? change)
    {
        DateTime now = clock().GetUtcNow().UtcDateTime;
        Dictionary<string, object> claims = new()
        {
            ["sub"] = account.Subject,
            ["email"] = account.Email,
            ["email_verified"] = ShouldSendEmailVerifiedAsText ? account.IsEmailVerified.ToString().ToLowerInvariant() : account.IsEmailVerified,
            ["name"] = account.Name ?? account.Email,
        };
        if (account.Picture is { } picture)
            claims["picture"] = picture;
        if (account.Groups is { } groups)
            claims["groups"] = groups.ToArray();

        SecurityTokenDescriptor token = new()
        {
            Issuer = StatedIssuer,
            Audience = CLIENT_ID,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + TOKEN_LIFETIME,
            SigningCredentials = new SigningCredentials(SIGNING_KEY, SecurityAlgorithms.RsaSha256),
            Claims = claims,
        };
        change?.Invoke(token);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(token);
    }

    private HttpResponseMessage AnswerUserInfo(HttpRequestMessage request) =>
        request.Headers.Authorization is { Scheme: "Bearer", Parameter: ACCESS_TOKEN } && UserInfo is { } said ? Json(said) : new HttpResponseMessage(HttpStatusCode.Unauthorized);

    private HttpResponseMessage Refresh(HttpRequestMessage request, string refreshToken)
    {
        if (!IsHasana(request.Headers.Authorization) || !_refreshTokens.TryRemove(refreshToken, out string? subject))
            return Refusal(HttpStatusCode.BadRequest, "invalid_grant");

        Interlocked.Increment(ref _refreshCount);
        if (IsGoogle)
            _refreshTokens[refreshToken] = subject;

        string? idToken = RefreshedAccount is { } account ? IdTokenOf(account, ChangeRefreshedIdToken) : null;
        return Json(new { access_token = ACCESS_TOKEN, token_type = "Bearer", expires_in = 300, id_token = idToken, refresh_token = IsGoogle ? null : IssueRefreshToken(subject) });
    }

    private string IssueRefreshToken(string subject)
    {
        string token = Guid.NewGuid().ToString("N");
        _refreshTokens[token] = subject;
        return token;
    }

    private static bool IsHasana(AuthenticationHeaderValue? authorization) =>
        authorization is { Scheme: "Basic", Parameter: { } credentials } &&
        Encoding.UTF8.GetString(Convert.FromBase64String(credentials)) == $"{CLIENT_ID}:{Uri.EscapeDataString(CLIENT_SECRET)}";

    /// <summary>An authorization code's sign-in, waiting for Hasana to redeem it.</summary>
    private sealed record Grant(ProviderAccount Account, string Nonce, string RedirectUri, string CodeChallenge, bool HasRefreshToken);
}
