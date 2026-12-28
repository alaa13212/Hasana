using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Domain.Agents;
using Microsoft.AspNetCore.Http;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentPersonTools(IAgentProfileService profiles, IHttpContextAccessor accessor) : IAgentPersonTools
{
    public async Task<WhoamiResult> WhoamiAsync(CancellationToken cancellationToken)
    {
        AgentAccess access = Enum.Parse<AgentAccess>(accessor.HttpContext!.User.FindFirstValue(AgentClaims.ACCESS)!);
        return new WhoamiResult(await profiles.GetAsync(cancellationToken), AgentScopes.Of(access));
    }
}
