using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Hasana.Application.Agents;
using Hasana.Domain.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Apis.Agents;

/// <summary>Signs a call of the MCP endpoint in by its access token, and tells a client without one where to get it.</summary>
internal sealed class AgentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAgentTokenService tokens,
    IHasanaAddress hasana) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SCHEME = "Agent";

    private const string BEARER = "Bearer";

    private string? AccessToken =>
        AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out AuthenticationHeaderValue? header)
        && BEARER.Equals(header.Scheme, StringComparison.OrdinalIgnoreCase)
            ? header.Parameter
            : null;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (AccessToken is not { } token)
            return AuthenticateResult.NoResult();
        if (await tokens.AuthenticateAsync(token, Context.RequestAborted) is not { } agent)
            return AuthenticateResult.Fail("The access token is not good.");

        Claim[] claims = [new(ClaimTypes.NameIdentifier, agent.PersonId.ToInvariantString()), new(AgentClaims.ACCESS, agent.Access.ToString())];
        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, SCHEME));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SCHEME));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        string metadata = hasana.Root + AgentAddresses.RESOURCE_METADATA_PATH + AgentAddresses.MCP_PATH;
        string error = AccessToken is null ? string.Empty : ", error=\"invalid_token\"";
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = $"{BEARER} resource_metadata=\"{metadata}\"{error}";
        return Task.CompletedTask;
    }
}
