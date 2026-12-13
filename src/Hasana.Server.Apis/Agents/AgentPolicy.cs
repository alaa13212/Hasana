using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Application.Agents;
using Hasana.Server.Apis.AuthenticatorCodes;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     Who may call the MCP endpoint: an agent's access token, of a person who is not held back, from no web page other
///     than Hasana's own.
/// </summary>
internal static class AgentPolicy
{
    public const string NAME = "Agent";

    public static void Configure(AuthorizationPolicyBuilder policy) => policy
        .AddAuthenticationSchemes(AgentAuthenticationHandler.SCHEME)
        .RequireAuthenticatedUser()
        .RequireAssertion(AuthenticatorCodeGate.AllowsAsync)
        .RequireAssertion(IsFromOwnOrigin);

    private static bool IsFromOwnOrigin(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http || http.Request.Headers.Origin.ToString() is not { Length: > 0 } origin)
            return true;

        Uri root = new(http.RequestServices.GetRequiredService<IHasanaAddress>().Root);
        return string.Equals(origin, root.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
    }
}
