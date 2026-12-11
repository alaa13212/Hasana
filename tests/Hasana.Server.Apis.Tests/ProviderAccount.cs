namespace Hasana.Server.Apis.Tests;

/// <summary>An account at the fake sign-in provider; <paramref name="Groups" /> is null when its ID token leaves the groups claim out.</summary>
public sealed record ProviderAccount(string Subject, string Email, bool IsEmailVerified = true, string? Name = null, IReadOnlyList<string>? Groups = null);
