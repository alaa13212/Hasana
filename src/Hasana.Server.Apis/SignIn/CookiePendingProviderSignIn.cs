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

    /// <summary>The most characters every browser takes for a cookie's name and value together.</summary>
    private const int MAX_COOKIE_LENGTH = 4096;

    private HttpContext Http => accessor.HttpContext ?? throw new InvalidOperationException("A provider sign-in exists only inside an HTTP request.");

    private IDataProtector Protector => protection.CreateProtector(PURPOSE);

    public void Keep(ProviderSignInTicket ticket)
    {
        string sealedTicket = Seal(ticket);
        if (COOKIE_NAME.Length + 1 + sealedTicket.Length > MAX_COOKIE_LENGTH)
            sealedTicket = Seal(ticket with { ReturnPath = null });

        Http.Response.Cookies.Append(COOKIE_NAME, sealedTicket, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            MaxAge = ProviderSignInTicket.LIFETIME,
        });
    }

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

    private string Seal(ProviderSignInTicket ticket) => Protector.Protect(JsonSerializer.Serialize(ticket));
}
