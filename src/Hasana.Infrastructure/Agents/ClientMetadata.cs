namespace Hasana.Infrastructure.Agents;

/// <summary>What a client metadata document says of its client.</summary>
internal sealed record ClientMetadata(string Name, string[] ReturnAddresses);
