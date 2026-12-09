namespace Hasana.Application.SignIn;

/// <summary>What a person types to sign in with their password account.</summary>
public sealed record PasswordSignIn(string Email, string Password);
