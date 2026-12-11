namespace Hasana.Application.SignIn;

/// <summary>A session that is due its re-check.</summary>
/// <param name="PersonId">The person the session belongs to.</param>
/// <param name="ProviderRefreshToken">The sign-in provider's refresh token the session holds, or null when it holds none.</param>
public readonly record struct SessionToRecheck(long PersonId, string? ProviderRefreshToken);
