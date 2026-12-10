using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up and starts a session unless the person has an authenticator code.</summary>
internal interface IPasswordLinkCompletion
{
    /// <summary>
    ///     Saves <paramref name="password" /> as the link's person's password with the link removed, then starts their session
    ///     when they have no authenticator code, whom sign-in must still ask for it;
    ///     false, with nothing saved, when another request used the link first.
    /// </summary>
    Task<bool> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken);
}
