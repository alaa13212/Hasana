using Hasana.Application.Agents;

namespace Hasana.Server.Apis.Agents;

/// <summary>What the <c>whoami</c> tool answers: the person the agent acts for and what it may do.</summary>
internal sealed record WhoamiResult(AgentProfile Person, string Access);
