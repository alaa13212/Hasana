namespace Hasana.Application.Agents;

/// <summary>What a client says of itself to register.</summary>
public sealed record ClientRegistration(string? Name, IReadOnlyList<string>? ReturnAddresses);
