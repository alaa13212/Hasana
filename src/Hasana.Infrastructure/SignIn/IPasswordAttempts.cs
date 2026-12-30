using Hasana.Application.Refusals;
using Hasana.Domain.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Limits how fast passwords are tried for one email, at sign-in and to change the password.</summary>
internal interface IPasswordAttempts
{
    /// <summary>
    ///     Counts one more attempt for the normalised <paramref name="email" /> as wrong until <see cref="ForgetAsync" />; refuses with
    ///     <see cref="Refusal.TooManySignInAttempts" />, counting nothing, less than <see cref="WrongPasswordCount.WAIT" /> after the last one once
    ///     there were <see cref="WrongPasswordCount.MAX_WITHOUT_WAIT" />, whether or not a person has the email.
    /// </summary>
    Task TakeAsync(string email, CancellationToken cancellationToken);

    /// <summary>Starts the count of the normalised <paramref name="email" /> again.</summary>
    Task ForgetAsync(string email, CancellationToken cancellationToken);
}
