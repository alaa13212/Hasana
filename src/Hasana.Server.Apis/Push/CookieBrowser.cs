using Hasana.Application.Push;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.Push;

/// <summary>A browser told from every other by a key in a cookie that signing out leaves there.</summary>
internal sealed class CookieBrowser(IHttpContextAccessor accessor) : ICurrentBrowser
{
    private const string COOKIE_NAME = "hasana.browser";

    /// <summary>The longest browsers keep a cookie.</summary>
    private static readonly TimeSpan LIFETIME = TimeSpan.FromDays(400);

    private Guid? _kept;

    public Guid? Key => _kept ?? (Guid.TryParse(accessor.HttpContext?.Request.Cookies[COOKIE_NAME], out Guid key) ? key : null);

    public string UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString() ?? string.Empty;

    public Guid KeepKey()
    {
        if (_kept is { } kept)
            return kept;

        HttpContext http = accessor.HttpContext ?? throw new InvalidOperationException("A browser exists only inside an HTTP request.");
        Guid key = Key ?? Guid.NewGuid();
        http.Response.Cookies.Append(COOKIE_NAME, key.ToString(), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, MaxAge = LIFETIME });
        _kept = key;
        return key;
    }
}
