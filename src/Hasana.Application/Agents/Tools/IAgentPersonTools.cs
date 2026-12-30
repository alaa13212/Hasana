using System.ComponentModel;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools about the person the agent acts for.</summary>
public interface IAgentPersonTools
{
    [AgentTool("whoami", "Who am I", Access = AgentAccess.ReadOnly)]
    [Description("The person you act for: person.id, which the tools that take the ids of people take for your own person, name, email, organisation, teams and roles, and your access: read, read-write, or read-write-review, which may also give the person's verdicts and answer their Decision requests.")]
    Task<WhoamiResult> WhoamiAsync(CancellationToken cancellationToken);
}
