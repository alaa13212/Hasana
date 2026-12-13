namespace Hasana.Server.Apis.Agents;

/// <summary>The claims only an agent's call carries, beside its person's id.</summary>
internal static class AgentClaims
{
    /// <summary>The <see cref="Domain.Agents.AgentAccess" /> the person gave the connection.</summary>
    public const string ACCESS = "hasana.agent-access";
}
