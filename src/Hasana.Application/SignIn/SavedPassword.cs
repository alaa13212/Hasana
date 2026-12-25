namespace Hasana.Application.SignIn;

/// <summary>What came of the password a reset link or an invite set.</summary>
/// <param name="ShouldUseProvider">Whether the person signs in through the sign-in provider, their password starting no session now.</param>
public sealed record SavedPassword(bool ShouldUseProvider);
