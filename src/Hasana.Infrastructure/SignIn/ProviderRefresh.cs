namespace Hasana.Infrastructure.SignIn;

/// <summary>What the sign-in provider gave for a refresh token.</summary>
/// <param name="RefreshToken">The refresh token to keep from now on, which is a new one when the provider rotates them.</param>
/// <param name="IdToken">The ID token as sent, not yet checked, or null when the provider sent none.</param>
internal sealed record ProviderRefresh(string RefreshToken, string? IdToken);
