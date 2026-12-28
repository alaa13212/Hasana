using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentProjectTools(IAgentProjectWriter writer) : IAgentProjectTools
{
    public Task<AgentMadeProject> CreateProjectAsync(NewAgentProject project, CancellationToken cancellationToken) => writer.CreateProjectAsync(project, cancellationToken);

    public async Task<AgentPage<AgentNamed>> ChangeSectionsAsync(AgentSectionsChange change, CancellationToken cancellationToken) => new(await writer.ChangeSectionsAsync(change, cancellationToken));
}
