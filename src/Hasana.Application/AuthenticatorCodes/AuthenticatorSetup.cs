namespace Hasana.Application.AuthenticatorCodes;

/// <param name="Secret">The secret as Base32 text, to type into an authenticator app.</param>
/// <param name="Address">The otpauth address that holds the secret, which an authenticator app opens.</param>
public sealed record AuthenticatorSetup(string Secret, string Address);
