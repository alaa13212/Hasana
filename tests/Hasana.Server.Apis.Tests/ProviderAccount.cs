namespace Hasana.Server.Apis.Tests;

/// <summary>An account at the fake sign-in provider; <paramref name="Groups" /> is null when its ID token leaves the groups claim out, and <paramref name="Picture" /> when it leaves the picture claim out.</summary>
public sealed record ProviderAccount(string Subject, string Email, bool IsEmailVerified = true, string? Name = null, IReadOnlyList<string>? Groups = null, string? Picture = null);
