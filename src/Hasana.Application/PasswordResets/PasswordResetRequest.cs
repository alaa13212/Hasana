using Hasana.Application.Validation;

namespace Hasana.Application.PasswordResets;

/// <summary>The email of the password account whose password is forgotten.</summary>
public sealed class PasswordResetRequest
{
    [ValidEmailAddress]
    public string Email { get; set; } = string.Empty;
}
