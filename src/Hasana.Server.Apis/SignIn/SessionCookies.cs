using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.SignIn;

/// <summary>Reads and writes the session cookie, leaving out a renewal whose answer starts at or after the time set by <see cref="RenewOnlyBefore" />.</summary>
internal sealed class SessionCookies : ICookieManager
{
    private const string RENEW_BEFORE_ITEM = "hasana.renew-before";

    private readonly ChunkingCookieManager _cookies = new();

    /// <summary>Makes the cookie the request <paramref name="http" /> renews reach the browser only when its answer starts before <paramref name="end" />.</summary>
    public static void RenewOnlyBefore(HttpContext http, DateTimeOffset end) => http.Items[RENEW_BEFORE_ITEM] = end;

    /// <summary>Lets the request <paramref name="http" /> write its cookie whenever its answer starts.</summary>
    public static void AllowWriting(HttpContext http) => http.Items.Remove(RENEW_BEFORE_ITEM);

    public string? GetRequestCookie(HttpContext context, string key) => _cookies.GetRequestCookie(context, key);

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
    {
        if (context.Items[RENEW_BEFORE_ITEM] is DateTimeOffset end && context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow() >= end)
            return;

        _cookies.AppendResponseCookie(context, key, value, options);
    }

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) => _cookies.DeleteCookie(context, key, options);
}
