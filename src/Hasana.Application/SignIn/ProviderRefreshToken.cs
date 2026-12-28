namespace Hasana.Application.SignIn;

/// <summary>A refresh token a sign-in provider gave Hasana.</summary>
/// <param name="Issuer">The issuer of the provider that gave it, or empty when that is not on record.</param>
/// <param name="Value">The token itself.</param>
public readonly record struct ProviderRefreshToken(string Issuer, string Value);
