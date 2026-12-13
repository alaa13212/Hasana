namespace Hasana.Application.Agents;

/// <summary>A client as Hasana registered it.</summary>
public sealed record RegisteredAgentClient(string ClientId, string Name, IReadOnlyList<string> ReturnAddresses, DateTimeOffset RegisteredAt);
