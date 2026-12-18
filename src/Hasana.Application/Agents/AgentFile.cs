namespace Hasana.Application.Agents;

/// <summary>A file an agent attaches: its name and its bytes as Base64.</summary>
public sealed record AgentFile(string Name, string ContentBase64);
