namespace Hasana.Application.Agents;

/// <summary>A client's trade of a refresh token for fresh tokens.</summary>
public sealed record TokenRefresh(string? RefreshToken, string? ClientId, string? Resource);
