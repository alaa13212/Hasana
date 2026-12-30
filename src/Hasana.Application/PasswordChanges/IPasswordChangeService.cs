using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.PasswordChanges;

/// <summary>The password of the session's person.</summary>
[RemoteService]
public interface IPasswordChangeService
{
    /// <summary>
    ///     Replaces the current password, goes on with the session here and ends the person's agents, push in other browsers, unused reset link and, at their re-checks, other sessions. Refuses with
    ///     <see cref="Refusal.WrongPassword" />, <see cref="Refusal.TooManyPasswordAttempts" />, <see cref="Refusal.NoPasswordAccount" />, <see cref="Refusal.SessionEndedBySecurityChange" />
    ///     or, while password sign-in is off, <see cref="Refusal.PasswordSignInOff" />.
    /// </summary>
    [Authorize]
    Task ChangeAsync(PasswordChangeForm form, CancellationToken cancellationToken);
}
