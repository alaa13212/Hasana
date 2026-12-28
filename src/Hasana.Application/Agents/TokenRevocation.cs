namespace Hasana.Application.Agents;

/// <summary>A client giving up its connection, by its refresh token or its access token.</summary>
public sealed record TokenRevocation(string? Token, string? ClientId);
