namespace Hasana.Application.SignIn;

/// <summary>What came of the password a reset link or an invite set.</summary>
/// <param name="ShouldUseProvider">Whether the person signs in through the sign-in provider, their password starting no session now.</param>
public sealed record SavedPassword(bool ShouldUseProvider)
{
    /// <summary>The person signs in through the sign-in provider next.</summary>
    public static readonly SavedPassword FOR_THE_PROVIDER = new(true);

    /// <summary>The person goes on with the session they have here, or signs in with the password.</summary>
    public static readonly SavedPassword FOR_PASSWORD_SIGN_IN = new(false);
}
