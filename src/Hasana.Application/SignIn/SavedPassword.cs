namespace Hasana.Application.SignIn;

/// <summary>What came of the password a reset link or an invite set.</summary>
/// <param name="ShouldUseProvider">Whether the person signs in through the sign-in provider, their password starting no session now.</param>
/// <param name="ShouldSignInWithCode">Whether the person has no session here and signs in with the password and their authenticator code.</param>
public sealed record SavedPassword(bool ShouldUseProvider, bool ShouldSignInWithCode = false)
{
    /// <summary>The person signs in through the sign-in provider next.</summary>
    public static readonly SavedPassword FOR_THE_PROVIDER = new(true);

    /// <summary>The person signs in with the password and their authenticator code next.</summary>
    public static readonly SavedPassword FOR_SIGN_IN_WITH_CODE = new(false, true);

    /// <summary>The person goes on with the session they have here.</summary>
    public static readonly SavedPassword FOR_SESSION_HERE = new(false);
}
