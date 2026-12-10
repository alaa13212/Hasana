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

    /// <summary>Whether <paramref name="person" /> is held back until they add an authenticator code.</summary>
    Task<bool> ShouldAddAsync(Person person, CancellationToken cancellationToken);
}
