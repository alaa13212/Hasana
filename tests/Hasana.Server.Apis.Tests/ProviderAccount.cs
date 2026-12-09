namespace Hasana.Server.Apis.Tests;

/// <summary>An account at the fake sign-in provider.</summary>
public sealed record ProviderAccount(string Subject, string Email, bool IsEmailVerified = true, string? Name = null);
