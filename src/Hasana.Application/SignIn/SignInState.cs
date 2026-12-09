namespace Hasana.Application.SignIn;

/// <param name="IsSetUp">Whether the Setup page has run; false only on a fresh install.</param>
/// <param name="Person">The person this browser's session belongs to, or null when it has none.</param>
/// <param name="CanResetPassword">Whether the install sends email, so a forgotten password can be reset.</param>
/// <param name="IsPasswordSignInOn">Whether people may sign in with a password; false once only the sign-in provider is used.</param>
/// <param name="IsProviderConnected">Whether a sign-in provider is connected.</param>
public sealed record SignInState(
    bool IsSetUp,
    SignedInPerson? Person,
    bool CanResetPassword,
    bool IsPasswordSignInOn = true,
    bool IsProviderConnected = false);
