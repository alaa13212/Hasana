using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The last step of an <see cref="IPasswordLink" />: sets the password, uses the link up, starts the count of wrong passwords again, ends what it ends and starts or keeps a session here where the person may have one.</summary>
internal interface IPasswordLinkCompletion
{
    /// <summary>
    ///     Sets <paramref name="password" />, removes the link, ends the person's other access when <see cref="IPasswordLink.ShouldEndOtherAccess" />
    ///     and starts a session here; a person with an authenticator code, or one <see cref="IPasswordSignIns" /> does not allow, only keeps the live session they have here. Null, with nothing saved, when another request used the link first, its <see cref="IPasswordLink.NeededAdminId" /> is no active workspace admin or it needs a current email the person no longer has.
    ///     Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, and with <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    Task<SavedPassword?> TryCompleteAsync(IPasswordLink link, string password, CancellationToken cancellationToken);

    /// <summary>Whether the admin <paramref name="link" /> needs is an active workspace admin, and its person's email is current when it needs that.</summary>
    Task<bool> IsUsableAsync(IPasswordLink link, CancellationToken cancellationToken);
}
