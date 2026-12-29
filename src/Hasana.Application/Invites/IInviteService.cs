using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Invites;

/// <summary>
///     Invites: a workspace admin invites a named person, who opens the link and sets the password of their password
///     account. Calls a workspace admin makes refuse anyone else with <see cref="Refusal.NotWorkspaceAdmin" />.
/// </summary>
[RemoteService]
public interface IInviteService
{
    /// <summary>The invites waiting to be accepted, expired ones and those whose link stopped working included, newest first.</summary>
    [Authorize]
    Task<IReadOnlyList<WaitingInvite>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Invites the person with this email, emailing the link when the install sends email; someone already invited gets a fresh one, and someone who has not joined takes the name of <paramref name="form" />. Refuses with
    ///     <see cref="Refusal.AlreadyHasPasswordAccount" />, <see cref="Refusal.InvitedPersonDeactivated" />, <see cref="Refusal.PasswordSignInOff" />, or an <see cref="UnconfirmedInviteException" /> or
    ///     <see cref="Refusal.InvitedPersonChanged" /> as <see cref="InviteForm.ConfirmedPersonId" /> tells.
    /// </summary>
    [Authorize]
    [SecretAnswer]
    Task<SentInvite> InviteAsync(InviteForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends the invite again with a fresh link of the caller's own, good for <see cref="InviteLink.LIFETIME" />; the old link stops working.
    ///     Refuses with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, and with <see cref="Refusal.InvitedPersonDeactivated" /> for a deactivated person.
    /// </summary>
    [Authorize]
    [SecretAnswer]
    Task<SentInvite> ResendAsync(long inviteId, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes a waiting invite, whose link stops at once, and with it its person when they never joined and nothing refers to them. Refuses with
    ///     <see cref="Refusal.UnknownInvite" /> once it was accepted or cancelled.
    /// </summary>
    [Authorize]
    Task CancelAsync(long inviteId, CancellationToken cancellationToken);

    /// <summary>
    ///     Who the invite behind this link is for; refuses with <see cref="Refusal.InvalidInviteLink" />, also
    ///     while the person who sent the link is no active workspace admin, or with <see cref="Refusal.InviteExpired" />.
    /// </summary>
    [AllowAnonymous]
    Task<InviteDetails> OpenAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the invited person's password, uses up the invite and starts their session, unless only the sign-in provider signs them in now; refuses as
    ///     <see cref="OpenAsync" /> does, and with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, leaving the
    ///     invite waiting.
    /// </summary>
    [AllowAnonymous]
    Task<SavedPassword> AcceptAsync(AcceptInviteForm form, CancellationToken cancellationToken);
}
