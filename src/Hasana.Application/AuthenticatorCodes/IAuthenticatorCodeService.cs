using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.AuthenticatorCodes;

/// <summary>
///     The authenticator code of the session's person's password account. Every call needs a session, even one held
///     back until it adds its authenticator code.
/// </summary>
[RemoteService]
public interface IAuthenticatorCodeService
{
    /// <summary>Whether the session's person has a password account and an authenticator code, whether they must add one, and whether adding it takes their password and removing it takes the code.</summary>
    [Authorize(Policy = SessionPolicy.NAME)]
    Task<AuthenticatorCodeStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     A new secret for the session's person to enter in their authenticator app, nothing saved until they
    ///     <see cref="AddAsync" /> it; refuses with <see cref="Refusal.NoPasswordAccount" /> without a password account.
    /// </summary>
    [Authorize(Policy = SessionPolicy.NAME)]
    [SecretAnswer]
    Task<AuthenticatorSetup> StartSetupAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the secret as the session's person's authenticator code, uses the code up and ends their other sessions, their agent connections and Push in other browsers;
    ///     refuses with <see cref="Refusal.WrongAuthenticatorCode" />, <see cref="Refusal.AuthenticatorCodeAlreadySet" />, <see cref="Refusal.NoPasswordAccount" />, <see cref="Refusal.SessionEndedBySecurityChange" />
    ///     or, in a session started with a password, <see cref="Refusal.WrongPassword" /> or <see cref="Refusal.TooManyPasswordAttempts" />.
    /// </summary>
    [Authorize(Policy = SessionPolicy.NAME)]
    Task AddAsync(AddAuthenticatorCodeForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes the session's person's authenticator code once the code their app shows matches, and ends what <see cref="AddAsync" /> ends. A workspace admin signed in with an admin sign-in link gives no code, and the change list says that it was removed. Refuses with
    ///     <see cref="Refusal.WrongAuthenticatorCode" />, <see cref="Refusal.TooManyAuthenticatorCodeAttempts" />, <see cref="Refusal.AuthenticatorCodeNotSet" /> or <see cref="Refusal.SessionEndedBySecurityChange" />.
    /// </summary>
    [Authorize(Policy = SessionPolicy.NAME)]
    Task RemoveAsync(RemoveAuthenticatorCodeForm form, CancellationToken cancellationToken);
}
