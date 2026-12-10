using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up and starts a session unless the person has an authenticator code.</summary>
internal interface IPasswordLinkCompletion
{
    /// <summary>
    ///     Saves <paramref name="password" /> as the link's person's password with the link removed, then starts their session
    ///     unless they have an authenticator code; false, with nothing saved, when another request used the link first;
    ///     refuses with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    Task<bool> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken);
}
