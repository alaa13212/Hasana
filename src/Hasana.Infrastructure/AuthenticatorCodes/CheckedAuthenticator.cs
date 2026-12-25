using Hasana.Application.SignIn;
using Hasana.Domain.SignIn;

namespace Hasana.Infrastructure.AuthenticatorCodes;

/// <summary>An authenticator whose code matched, ready to be added to a person.</summary>
/// <param name="Step">The step of the code that matched, which adding it uses up.</param>
/// <param name="SignIn">The sign-in of the session that adds it, which no password reset may have ended.</param>
internal readonly record struct CheckedAuthenticator(string EncryptedSecret, long Step, SessionSignIn SignIn)
{
    /// <summary>Whether the person's password was accepted for it, so that it must still be the current one.</summary>
    public bool IsPasswordChecked => SignIn.Method == SignInMethod.Password;
}
