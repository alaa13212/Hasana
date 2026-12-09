namespace Hasana.Infrastructure.SignIn;

/// <summary>Who signed in at the provider, read from a checked ID token; email and name are null when the provider sent none.</summary>
/// <param name="Subject">The provider's lasting id for the account.</param>
internal sealed record ProviderIdentity(string Subject, string? Email, bool IsEmailVerified, string? Name);
