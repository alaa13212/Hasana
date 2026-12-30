using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.AuthenticatorCodes;

/// <summary>What Hasana asks of a person about their authenticator code.</summary>
internal interface IAuthenticatorCodeChecks
{
    /// <summary>
    ///     Accepts <paramref name="code" /> as the one <paramref name="person" />'s authenticator app shows now, using it up so it
    ///     works once; refuses with <see cref="Refusal.WrongAuthenticatorCode" /> when it does not match or was used, and
    ///     with <see cref="Refusal.TooManyAuthenticatorCodeAttempts" /> after five wrong ones in a row, whatever the code, for fifteen minutes.
    /// </summary>
    Task AcceptAsync(Person person, string code, CancellationToken cancellationToken);

    /// <summary>
    ///     Accepts <paramref name="password" /> as <paramref name="person" />'s current one for adding an authenticator code or changing the password, leaving
    ///     the attempt counted until <see cref="AddAsync" /> or <see cref="ReplacePasswordAsync" />; refuses with <see cref="Refusal.WrongPassword" /> when it is not, and with
    ///     <see cref="Refusal.TooManyPasswordAttempts" /> after five wrong ones in a row, whatever the password, for fifteen minutes.
    /// </summary>
    Task AcceptPasswordAsync(Person person, string password, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds <paramref name="authenticator" /> to <paramref name="person" /> and uses its code up; refuses, for what happened meanwhile, with <see cref="Refusal.AuthenticatorCodeAlreadySet" />
    ///     when another was added and <see cref="Refusal.WrongPassword" /> when the password accepted for it was replaced.
    /// </summary>
    Task AddAsync(Person person, CheckedAuthenticator authenticator, CancellationToken cancellationToken);

    /// <summary>Removes the authenticator code of the person with <paramref name="personId" /> and starts the count of attempts again.</summary>
    Task RemoveAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Gives <paramref name="person" /> the password with <paramref name="hash" /> and takes back the attempt <see cref="AcceptPasswordAsync" /> counted, those wrong before it staying counted;
    ///     refuses with <see cref="Refusal.WrongPassword" /> when the password accepted was replaced meanwhile.
    /// </summary>
    Task ReplacePasswordAsync(Person person, string hash, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="person" /> is held back until they add an authenticator code.</summary>
    Task<bool> ShouldAddAsync(Person person, CancellationToken cancellationToken);
}
