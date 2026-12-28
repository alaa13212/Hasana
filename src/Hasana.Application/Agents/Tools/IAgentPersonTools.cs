using System.ComponentModel;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools about the person the agent acts for.</summary>
public interface IAgentPersonTools
{
    [AgentTool("whoami", "Who am I", IsReadOnly = true)]
    [Description("The person you act for: name, email, organisation, teams and roles, and whether you may only read or also change.")]
    Task<WhoamiResult> WhoamiAsync(CancellationToken cancellationToken);
}
