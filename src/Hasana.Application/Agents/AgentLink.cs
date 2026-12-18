namespace Hasana.Application.Agents;

/// <summary>A link an agent attaches: an http or https address and the title it shows, none to show the address.</summary>
public sealed record AgentLink(string Url, string? Name = null);
