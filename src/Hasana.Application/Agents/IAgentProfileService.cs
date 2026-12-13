namespace Hasana.Application.Agents;

/// <summary>Reads who the current person is, for an agent acting as them; on the server only.</summary>
public interface IAgentProfileService
{
    Task<AgentProfile> GetAsync(CancellationToken cancellationToken);
}
