using System.Security.Cryptography;
using System.Text;

namespace Hasana.Demo.Site;

/// <summary>One of the demo site's codes, and the cookie of a browser that gave it.</summary>
internal sealed class DemoAccess(string cookie, string? code)
{
    private static readonly TimeSpan LIFETIME = TimeSpan.FromDays(90);

    /// <summary>Whether <paramref name="http" /> comes from a browser that gave the code, or there is none to give.</summary>
    public bool IsOpenTo(HttpContext http) => code is null || http.Request.Cookies[cookie] is { } held && IsSame(held, SealOf(code));

    /// <summary>Remembers the browser when <paramref name="given" /> is the code; false when it is not.</summary>
    public bool TryOpen(HttpContext http, string given)
    {
        if (code is null || !IsSame(given.Trim(), code))
            return false;

        http.Response.Cookies.Append(cookie, SealOf(code), new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps || http.Request.Headers["X-Forwarded-Proto"] == Uri.UriSchemeHttps,
            SameSite = SameSiteMode.Strict,
            MaxAge = LIFETIME,
        });
        return true;
    }

    private static string SealOf(string code) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(code), "hasana demo"u8));

    private static bool IsSame(string one, string other) => CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(one)), SHA256.HashData(Encoding.UTF8.GetBytes(other)));
}
