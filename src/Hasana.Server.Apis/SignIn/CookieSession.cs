using System.Globalization;
using System.Security.Claims;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Server.Apis.Agents;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.SignIn;

/// <summary>
///     A session kept in a sealed cookie, which ends <see cref="LIFETIME" /> after its last use, live updates aside, and is re-checked
///     as <see cref="ISessionRechecks" /> says. An agent's call has its person and no cookie; outside a request it is nobody's.
/// </summary>
internal sealed class CookieSession(IHttpContextAccessor accessor, IPushHere push, TimeProvider clock) : ICurrentSession
{
    private const string COOKIE_NAME = "hasana.session";

    /// <summary>The query parameter that names an open connection in the live updates' requests.</summary>
    private const string CONNECTION_PARAMETER = "id";

    private const string RECHECKED_AT_ITEM = "hasana.rechecked-at";
    private const string RECHECK_DUE_ITEM = "hasana.recheck-due";
    private const string REFRESH_TOKEN_NAME = "refresh_token";
    private const string PROVIDER_ISSUER_ITEM = "hasana.provider-issuer";
    private const string SIGN_IN_METHOD_ITEM = "hasana.sign-in-method";
    private const string VERSION_ITEM = "hasana.session-version";
    private const string GROUPS_READ_AT_ITEM = "hasana.groups-read-at";

    private static readonly TimeSpan LIFETIME = TimeSpan.FromDays(30);

    /// <summary>How old a cookie gets before its next use seals a fresh one.</summary>
    private static readonly TimeSpan RENEW_AFTER = TimeSpan.FromMinutes(1);

    /// <summary>The longest an answer that has started takes to reach the browser.</summary>
    private static readonly TimeSpan ANSWER_TRAVEL = TimeSpan.FromMinutes(1);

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
        options.SlidingExpiration = false;
        options.CookieManager = new SessionCookies();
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
        HoldSignIn(properties, signIn);
        SessionCookies.AllowWriting(Http);
        await Http.SignInAsync(principal, properties);
    }

    public async Task<SessionSignIn> GetSignInAsync() =>
        SignInOf((await Http.AuthenticateAsync()).Properties ?? throw new InvalidOperationException("The browser has no live session."));

    public async Task ContinueAsync(int version)
    {
        AuthenticateResult current = await Http.AuthenticateAsync();
        if (current is not { Principal: { } principal, Properties: { } properties })
            throw new InvalidOperationException("The browser has no live session.");

        properties.Items[VERSION_ITEM] = version.ToInvariantString();
        SealAfresh(properties, clock.GetUtcNow());
        SessionCookies.AllowWriting(Http);
        await Http.SignInAsync(principal, properties);
    }

    public async Task EndAsync()
    {
        await push.EndAsync(Http.RequestAborted);
        await Http.SignOutAsync();
    }

    /// <summary>Re-checks a session that is due and seals it afresh, but for a request of a live updates connection already open, which is refused and leaves the cookie as it is.</summary>
    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        DateTimeOffset now = context.Options.TimeProvider!.GetUtcNow();
        bool isLiveUpdates = context.Request.Path.StartsWithSegments(LiveUpdateMessages.PATH);
        bool isOpeningConnection = isLiveUpdates && !context.Request.Query.ContainsKey(CONNECTION_PARAMETER);
        DateTimeOffset due = RecheckDueOf(context.Properties);
        if (due <= (isOpeningConnection ? now + SessionRecheck.EARLY_WINDOW : now))
        {
            if (isLiveUpdates && !isOpeningConnection)
            {
                context.RejectPrincipal();
                return;
            }

            if (!await RecheckAsync(context, now))
                return;

            due = RecheckDueOf(context.Properties);
            if (isLiveUpdates)
                await SealKeepingExpiryAsync(context, now);
            else
                SealAfresh(context, now);
        }
        else if (!isLiveUpdates && context.Properties.IssuedUtc is { } issued && now - issued >= RENEW_AFTER)
        {
            SealAfresh(context, now);
            SessionCookies.RenewOnlyBefore(context.HttpContext, due - SessionRecheck.EARLY_WINDOW - ANSWER_TRAVEL);
        }

        context.HttpContext.Items[RECHECK_DUE_ITEM] = due;
    }

    /// <summary>Seals the session into a fresh cookie that ends <see cref="LIFETIME" /> after <paramref name="now" />.</summary>
    private static void SealAfresh(CookieValidatePrincipalContext context, DateTimeOffset now)
    {
        SealAfresh(context.Properties, now);
        context.ShouldRenew = true;
    }

    /// <summary>Makes a cookie sealed with <paramref name="properties" /> one of <paramref name="now" /> that ends <see cref="LIFETIME" /> later.</summary>
    private static void SealAfresh(AuthenticationProperties properties, DateTimeOffset now)
    {
        properties.IssuedUtc = now;
        properties.ExpiresUtc = now + LIFETIME;
    }

    /// <summary>Seals the session into a fresh cookie that ends when the one it replaces would have.</summary>
    private static Task SealKeepingExpiryAsync(CookieValidatePrincipalContext context, DateTimeOffset now)
    {
        context.Properties.IssuedUtc = now;
        return context.HttpContext.SignInAsync(context.Principal!, context.Properties);
    }

    /// <summary>
    ///     The time <see cref="SessionRecheck.INTERVAL" /> after the session's last re-check, or when its groups stop being current if
    ///     that is sooner, or the earliest time when it has no re-check on record.
    /// </summary>
    private static DateTimeOffset RecheckDueOf(AuthenticationProperties properties) =>
        TimeOf(properties, RECHECKED_AT_ITEM) is { } checkedAt ? SignInOf(properties).NoLaterThanGroups(checkedAt + SessionRecheck.INTERVAL) : DateTimeOffset.MinValue;

    /// <summary>The time sealed into the cookie as <paramref name="item" />, or null when it has no readable one.</summary>
    private static DateTimeOffset? TimeOf(AuthenticationProperties properties, string item) =>
        properties.Items.TryGetValue(item, out string? text) &&
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time)
            ? time
            : null;

    /// <summary><paramref name="time" /> as <see cref="TimeOf" /> reads it.</summary>
    private static string TextOf(DateTimeOffset time) => time.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>Re-checks the session, in services of its own, and notes the outcome in its properties; false when the session has ended, and push in its browser with it. The browser of a deactivated person is told so and keeps its cookie, which each later call is refused with too.</summary>
    private static async Task<bool> RecheckAsync(CookieValidatePrincipalContext context, DateTimeOffset now)
    {
        long? personId = long.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out long id) ? id : null;
        SessionRecheck recheck = SessionRecheck.ENDED;
        await using AsyncServiceScope scope = context.HttpContext.RequestServices.CreateAsyncScope();
        if (personId is { } known)
        {
            ISessionRechecks rechecks = scope.ServiceProvider.GetRequiredService<ISessionRechecks>();
            recheck = await rechecks.RecheckAsync(new SessionToRecheck(known, SignInOf(context.Properties)), context.HttpContext.RequestAborted);
        }

        if (!recheck.IsLive)
        {
            await scope.ServiceProvider.GetRequiredService<IPushHere>().SilenceAsync(CancellationToken.None);
            context.RejectPrincipal();
            if (recheck.IsDeactivated)
                context.Response.Headers[SessionRecheck.DEACTIVATED_HEADER] = "1";
            else
                await context.HttpContext.SignOutAsync();

            return false;
        }

        MarkRecheckedAt(context.Properties, now);
        HoldSignIn(context.Properties, recheck.SignIn);
        return true;
    }

    /// <summary>The sign-in sealed into the cookie; one with no readable record of its method counts as a password sign-in, and one with none of its version as from before its person's version was ever raised.</summary>
    private static SessionSignIn SignInOf(AuthenticationProperties properties) => new(
        properties.Items.TryGetValue(SIGN_IN_METHOD_ITEM, out string? text) && Enum.TryParse(text, out SignInMethod method) ? method : SignInMethod.Password,
        properties.Items.TryGetValue(VERSION_ITEM, out string? number) && int.TryParse(number, CultureInfo.InvariantCulture, out int version) ? version : 0,
        ProviderTokenOf(properties),
        TimeOf(properties, GROUPS_READ_AT_ITEM));

    /// <summary>The provider's refresh token sealed into the cookie, with its issuer empty when the cookie has no record of it, or null when it holds none.</summary>
    private static ProviderRefreshToken? ProviderTokenOf(AuthenticationProperties properties) => properties.GetTokenValue(REFRESH_TOKEN_NAME) is { } token
        ? new ProviderRefreshToken(properties.Items.TryGetValue(PROVIDER_ISSUER_ITEM, out string? issuer) ? issuer ?? string.Empty : string.Empty, token)
        : null;

    private static void MarkRecheckedAt(AuthenticationProperties properties, DateTimeOffset at) =>
        properties.Items[RECHECKED_AT_ITEM] = TextOf(at);

    /// <summary>Notes <paramref name="signIn" /> in the properties, in place of the sign-in they held.</summary>
    private static void HoldSignIn(AuthenticationProperties properties, SessionSignIn signIn)
    {
        properties.Items[SIGN_IN_METHOD_ITEM] = signIn.Method.ToString();
        properties.Items[VERSION_ITEM] = signIn.Version.ToInvariantString();
        properties.StoreTokens(signIn.ProviderRefreshToken is { } token ? [new AuthenticationToken { Name = REFRESH_TOKEN_NAME, Value = token.Value }] : []);
        if (signIn.ProviderRefreshToken is { Issuer: { } issuer })
            properties.Items[PROVIDER_ISSUER_ITEM] = issuer;
        else
            properties.Items.Remove(PROVIDER_ISSUER_ITEM);

        if (signIn.GroupsReadAt is { } readAt)
            properties.Items[GROUPS_READ_AT_ITEM] = TextOf(readAt);
        else
            properties.Items.Remove(GROUPS_READ_AT_ITEM);
    }

    private static Task RespondAsync(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
