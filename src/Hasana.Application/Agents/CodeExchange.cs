namespace Hasana.Application.Agents;

/// <summary>A client's trade of an authorization code for tokens.</summary>
public sealed record CodeExchange(string? Code, string? ClientId, string? RedirectUri, string? CodeVerifier, string? Resource);
