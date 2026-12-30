using Hasana.Domain.PasswordResets;

namespace Hasana.Application.PasswordResets;

/// <summary>What the password reset page shows whoever opens a reset link.</summary>
/// <param name="HasAuthenticatorCode">Whether signing in with the new password takes an authenticator code too.</param>
public sealed record PasswordResetDetails(bool HasAuthenticatorCode)
{
    /// <summary>What <paramref name="reset" />, whose person is loaded, shows.</summary>
    public static PasswordResetDetails From(PasswordReset reset) => new(reset.Person.HasAuthenticatorCode);
}
