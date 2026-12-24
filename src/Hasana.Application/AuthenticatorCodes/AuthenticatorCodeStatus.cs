namespace Hasana.Application.AuthenticatorCodes;

/// <param name="HasPasswordAccount">Whether the person has a password account, the only kind an authenticator code protects.</param>
/// <param name="ShouldAddCode">Whether the person is held back until they add one, because codes are required and password sign-in is on.</param>
/// <param name="IsPasswordAsked">Whether adding a code takes the current password, because the session was started with one.</param>
public sealed record AuthenticatorCodeStatus(bool HasPasswordAccount, bool HasCode, bool ShouldAddCode, bool IsPasswordAsked);
