namespace Hasana.Infrastructure.AuthenticatorCodes;

/// <summary>An authenticator whose code matched, ready to be added to a person.</summary>
/// <param name="Step">The step of the code that matched, which adding it uses up.</param>
/// <param name="IsPasswordChecked">Whether the person's password was accepted for it, so that it must still be the current one.</param>
internal readonly record struct CheckedAuthenticator(string EncryptedSecret, long Step, bool IsPasswordChecked);
