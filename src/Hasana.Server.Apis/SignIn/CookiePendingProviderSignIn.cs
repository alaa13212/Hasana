using System.Security.Cryptography;
using System.Text.Json;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.SignIn;

/// <summary>A pending provider sign-in kept in a sealed, short-lived cookie of the browser that started it.</summary>
internal sealed class CookiePendingProviderSignIn(IHttpContextAccessor accessor, IDataProtectionProvider protection) : IPendingProviderSignIn
{
    private const string COOKIE_NAME = "hasana.provider-sign-in";
    private const string PURPOSE = "Hasana.ProviderSignIn";

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("A provider sign-in exists only inside an HTTP request.");

    private IDataProtector Protector => protection.CreateProtector(PURPOSE);

    public void Keep(ProviderSignInTicket ticket) =>
        Http.Response.Cookies.Append(COOKIE_NAME, Protector.Protect(JsonSerializer.Serialize(ticket)), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = Http.Request.IsHttps,
            MaxAge = ProviderSignInTicket.LIFETIME,
        });

    public ProviderSignInTicket? Take()
    {
        if (!Http.Request.Cookies.TryGetValue(COOKIE_NAME, out string? sealedTicket))
            return null;

        Http.Response.Cookies.Delete(COOKIE_NAME);
        try
        {
            return JsonSerializer.Deserialize<ProviderSignInTicket>(Protector.Unprotect(sealedTicket));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }
}
