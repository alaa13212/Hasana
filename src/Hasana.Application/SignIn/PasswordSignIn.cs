namespace Hasana.Application.SignIn;

/// <summary>What a person types to sign in with their password account.</summary>
public sealed record PasswordSignIn
{
    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
}
