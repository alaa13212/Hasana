using System.Globalization;
using System.Security.Claims;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Server.Apis.Agents;
using Hasana.Server.Apis.LiveUpdates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.SignIn;

/// <summary>
///     A session kept in a sealed cookie, which ends <see cref="LIFETIME" /> after its last use and is re-checked every
///     <see cref="SessionRecheck.INTERVAL" />, or up to <see cref="ChangesHub.CLOSING_SPREAD" /> sooner by live updates; an agent's call has its person, and no cookie. Outside a request, such as in
///     a background job, it is nobody's.
/// </summary>
internal sealed class CookieSession(IHttpContextAccessor accessor, IPushHere push, TimeProvider clock) : ICurrentSession
{
    private const string COOKIE_NAME = "hasana.session";
    private const string RECHECKED_AT_ITEM = "hasana.rechecked-at";
    private const string RECHECK_DUE_ITEM = "hasana.recheck-due";
    private const string REFRESH_TOKEN_NAME = "refresh_token";
    private const string SIGN_IN_METHOD_ITEM = "hasana.sign-in-method";

    private static readonly TimeSpan LIFETIME = TimeSpan.FromDays(30);

    /// <summary>How old a cookie gets before its next use seals a fresh one.</summary>
    private static readonly TimeSpan RENEW_AFTER = TimeSpan.FromMinutes(1);

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("A session exists only inside an HTTP request.");

    public long? PersonId =>
        long.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out long id) ? id : null;

    public bool IsAgent => accessor.HttpContext?.User.HasClaim(claim => claim.Type == AgentClaims.ACCESS) ?? false;

    /// <summary>Sets the cookie's name, lifetime and protections, and answers the HTTP API with 401 and 403 instead of redirects.</summary>
    public static void Configure(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = COOKIE_NAME;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = LIFETIME;
        options.SlidingExpiration = true;
        options.Events.OnValidatePrincipal = ValidateAsync;
        options.Events.OnRedirectToLogin = context => RespondAsync(context, StatusCodes.Status401Unauthorized);
        options.Events.OnRedirectToAccessDenied = context => RespondAsync(context, StatusCodes.Status403Forbidden);
    }

    /// <summary>When the session that made the request <paramref name="http" /> is due its next re-check.</summary>
    public static DateTimeOffset GetRecheckDue(HttpContext http) =>
        http.Items[RECHECK_DUE_ITEM] is DateTimeOffset due ? due : throw new InvalidOperationException("The request has no live session.");

    public async Task StartAsync(SignedInPerson person, SessionSignIn signIn)
    {
        await push.EndForOthersAsync(person.Id, Http.RequestAborted);
        Claim id = new(ClaimTypes.NameIdentifier, person.Id.ToInvariantString());
        ClaimsPrincipal principal = new(new ClaimsIdentity([id], CookieAuthenticationDefaults.AuthenticationScheme));
        AuthenticationProperties properties = new() { IsPersistent = true };
        MarkRecheckedAt(properties, clock.GetUtcNow());
        properties.Items[SIGN_IN_METHOD_ITEM] = signIn.Method.ToString();
        HoldRefreshToken(properties, signIn.ProviderRefreshToken);
        await Http.SignInAsync(principal, properties);
    }

    public async Task<SessionSignIn> GetSignInAsync() =>
        SignInOf((await Http.AuthenticateAsync()).Properties ?? throw new InvalidOperationException("The browser has no live session."));

    public async Task EndAsync()
    {
        await push.EndAsync(Http.RequestAborted);
        await Http.SignOutAsync();
    }

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        DateTimeOffset now = context.Options.TimeProvider!.GetUtcNow();
        bool isLiveUpdates = context.Request.Path.StartsWithSegments(LiveUpdateMessages.PATH);
        DateTimeOffset dueBy = isLiveUpdates ? now + ChangesHub.CLOSING_SPREAD : now;
        if (RecheckDueOf(context.Properties) <= dueBy && !await RecheckAsync(context, now))
            return;

        context.HttpContext.Items[RECHECK_DUE_ITEM] = RecheckDueOf(context.Properties);

        if (context.Properties.IssuedUtc is { } issued && now - issued >= RENEW_AFTER)
            context.ShouldRenew = true;
    }

    /// <summary>The time <see cref="SessionRecheck.INTERVAL" /> after the session's last re-check, or the earliest time when it has none on record.</summary>
    private static DateTimeOffset RecheckDueOf(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(RECHECKED_AT_ITEM, out string? text) &&
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset checkedAt)
            ? checkedAt + SessionRecheck.INTERVAL
            : DateTimeOffset.MinValue;

    /// <summary>Re-checks the session and seals the outcome into its cookie; false when the session has ended.</summary>
    private static async Task<bool> RecheckAsync(CookieValidatePrincipalContext context, DateTimeOffset now)
    {
        long? personId = long.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out long id) ? id : null;
        SessionRecheck recheck = SessionRecheck.ENDED;
        if (personId is { } known)
        {
            ISessionRechecks rechecks = context.HttpContext.RequestServices.GetRequiredService<ISessionRechecks>();
            recheck = await rechecks.RecheckAsync(new SessionToRecheck(known, SignInOf(context.Properties)), context.HttpContext.RequestAborted);
        }

        if (!recheck.IsLive)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
            return false;
        }

        MarkRecheckedAt(context.Properties, now);
        HoldRefreshToken(context.Properties, recheck.ProviderRefreshToken);
        context.ShouldRenew = true;
        return true;
    }

    /// <summary>The sign-in sealed into the cookie; one with no readable record of its method counts as a password sign-in.</summary>
    private static SessionSignIn SignInOf(AuthenticationProperties properties) => new(
        properties.Items.TryGetValue(SIGN_IN_METHOD_ITEM, out string? text) && Enum.TryParse(text, out SignInMethod method) ? method : SignInMethod.Password,
        properties.GetTokenValue(REFRESH_TOKEN_NAME));

    private static void MarkRecheckedAt(AuthenticationProperties properties, DateTimeOffset at) =>
        properties.Items[RECHECKED_AT_ITEM] = at.ToString("O", CultureInfo.InvariantCulture);

    private static void HoldRefreshToken(AuthenticationProperties properties, string? providerRefreshToken) =>
        properties.StoreTokens(providerRefreshToken is null ? [] : [new AuthenticationToken { Name = REFRESH_TOKEN_NAME, Value = providerRefreshToken }]);

    private static Task RespondAsync(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
