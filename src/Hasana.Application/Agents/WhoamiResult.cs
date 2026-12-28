namespace Hasana.Application.Agents;

/// <summary>What the <c>whoami</c> tool answers: the person the agent acts for and what it may do.</summary>
public sealed record WhoamiResult(AgentProfile Person, string Access);
