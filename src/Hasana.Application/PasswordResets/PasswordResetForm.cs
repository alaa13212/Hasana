using Hasana.Application.Validation;

namespace Hasana.Application.PasswordResets;

/// <summary>The new password, sent from a password reset link.</summary>
public sealed class PasswordResetForm
{
    /// <summary>The secret from the reset link.</summary>
    public string Token { get; set; } = string.Empty;

    [LongEnoughPassword]
    public string Password { get; set; } = string.Empty;
}
