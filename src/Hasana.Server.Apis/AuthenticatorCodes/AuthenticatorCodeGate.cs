using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.AuthenticatorCodes;

/// <summary>Holds a session whose person must add an authenticator code back from every call not marked <see cref="SessionPolicy" />, with <see cref="IAuthenticatorCodeGate.HELD_BACK_HEADER" /> on the answer.</summary>
internal static class AuthenticatorCodeGate
{
    /// <summary>Whether the call's person may continue: they need not add an authenticator code first.</summary>
    public static async Task<bool> AllowsAsync(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http || context.User.Identity?.IsAuthenticated != true || NeedsOnlyASession(http))
            return true;

        if (!await http.RequestServices.GetRequiredService<IAuthenticatorCodeGate>().MustAddAsync(http.RequestAborted))
            return true;

        http.Response.Headers[IAuthenticatorCodeGate.HELD_BACK_HEADER] = "1";
        return false;
    }

    private static bool NeedsOnlyASession(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(data => data.Policy == SessionPolicy.NAME) == true;
}
