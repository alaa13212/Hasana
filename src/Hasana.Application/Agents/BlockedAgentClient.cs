namespace Hasana.Application.Agents;

/// <summary>A client a workspace admin blocked for everyone.</summary>
public sealed record BlockedAgentClient(long Id, string Name, IReadOnlyList<string> ReturnAddresses, DateTimeOffset BlockedAt);
