using System.Globalization;
using System.Security.Claims;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.SignIn;

/// <summary>
///     A session kept in a sealed cookie that ends after <see cref="LIFETIME" /> without use. Every use more than
///     <see cref="RENEW_AFTER" /> after the cookie was sealed seals a fresh one, so the lifetime counts from the last use.
/// </summary>
internal sealed class CookieSession(IHttpContextAccessor accessor) : ICurrentSession
{
    public const string COOKIE_NAME = "hasana.session";

    public static readonly TimeSpan LIFETIME = TimeSpan.FromDays(30);
    public static readonly TimeSpan RENEW_AFTER = TimeSpan.FromMinutes(1);

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("A session exists only inside an HTTP request.");

    public long? PersonId =>
        long.TryParse(Http.User.FindFirstValue(ClaimTypes.NameIdentifier), CultureInfo.InvariantCulture, out long id) ? id : null;

    /// <summary>Sets the cookie's name, lifetime and protections, and answers the HTTP API with 401 and 403 instead of redirects.</summary>
    public static void Configure(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = COOKIE_NAME;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = LIFETIME;
        options.SlidingExpiration = true;
        options.Events.OnValidatePrincipal = RenewAsync;
        options.Events.OnRedirectToLogin = context => RespondAsync(context, StatusCodes.Status401Unauthorized);
        options.Events.OnRedirectToAccessDenied = context => RespondAsync(context, StatusCodes.Status403Forbidden);
    }

    public Task StartAsync(SignedInPerson person)
    {
        Claim id = new(ClaimTypes.NameIdentifier, person.Id.ToString(CultureInfo.InvariantCulture));
        ClaimsPrincipal principal = new(new ClaimsIdentity([id], CookieAuthenticationDefaults.AuthenticationScheme));
        return Http.SignInAsync(principal, new AuthenticationProperties { IsPersistent = true });
    }

    public Task EndAsync() => Http.SignOutAsync();

    private static Task RenewAsync(CookieValidatePrincipalContext context)
    {
        DateTimeOffset now = context.Options.TimeProvider!.GetUtcNow();
        if (context.Properties.IssuedUtc is { } issued && now - issued >= RENEW_AFTER)
            context.ShouldRenew = true;

        return Task.CompletedTask;
    }

    private static Task RespondAsync(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
