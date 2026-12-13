using System.ComponentModel;
using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Domain.Agents;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

[McpServerToolType]
internal sealed class WhoamiTool(IAgentProfileService profiles)
{
    [McpServerTool(Name = "whoami", Title = "Who am I", ReadOnly = true, UseStructuredContent = true)]
    [Description("The person you act for: name, email, organisation, teams and roles, and whether you may only read or also change.")]
    public async Task<WhoamiResult> WhoamiAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        AgentAccess access = Enum.Parse<AgentAccess>(user.FindFirstValue(AgentClaims.ACCESS)!);
        return new WhoamiResult(await profiles.GetAsync(cancellationToken), AgentScopes.Of(access));
    }
}
