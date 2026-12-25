namespace Hasana.Application.SignIn;

/// <param name="Person">The person this browser's session belongs to, or null when it has none.</param>
/// <param name="CanResetPassword">Whether the install sends email, so a forgotten password can be reset.</param>
/// <param name="IsPasswordForAdminsOnly">Whether a password signs in only workspace admins, and only while the provider fails.</param>
public sealed record SignInState(
    bool IsSetUp,
    SignedInPerson? Person,
    bool CanResetPassword,
    bool IsPasswordSignInOn = true,
    bool IsProviderConnected = false,
    bool ShouldAddAuthenticatorCode = false,
    bool IsPasswordForAdminsOnly = false);
