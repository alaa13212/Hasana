using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.AuthenticatorCodes;

/// <summary>Holds a session whose person must add an authenticator code back from every call not marked <see cref="SessionPolicy" />.</summary>
internal static class AuthenticatorCodeGate
{
    /// <summary>Whether the call's person may continue: they need not add an authenticator code first.</summary>
    public static async Task<bool> AllowsAsync(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http || context.User.Identity?.IsAuthenticated != true || NeedsOnlyASession(http))
            return true;

        IAuthenticatorCodeService codes = http.RequestServices.GetRequiredService<IAuthenticatorCodeService>();
        return !(await codes.GetStatusAsync(http.RequestAborted)).ShouldAddCode;
    }

    private static bool NeedsOnlyASession(HttpContext http) =>
        http.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(data => data.Policy == SessionPolicy.NAME) == true;
}
