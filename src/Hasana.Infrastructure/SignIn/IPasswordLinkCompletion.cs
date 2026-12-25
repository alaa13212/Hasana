using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up and starts a session unless the person has an authenticator code.</summary>
internal interface IPasswordLinkCompletion
{
    /// <summary>
    ///     Sets <paramref name="password" />, removes the link and starts the session, unless the person has an authenticator code; false, with
    ///     nothing saved, when another request used the link first or its <see cref="IPasswordLink.NeededAdminId" /> is no active workspace admin.
    ///     Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, and with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    Task<bool> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken);
}
