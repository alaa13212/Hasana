using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.People;

/// <summary>
///     The people of the workspace, managed by workspace admins; calls refuse anyone else with
///     <see cref="Refusal.NotWorkspaceAdmin" />.
/// </summary>
[RemoteService]
public interface IPersonService
{
    /// <summary>Every person in the workspace, deactivated ones included, with their teams, ordered by name.</summary>
    [Authorize]
    Task<IReadOnlyList<ListedPerson>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Deactivates a person: they cannot sign in from now on and their sessions end at the next re-check, within
    ///     <see cref="SignIn.SessionRecheck.INTERVAL" />, and their open tasks stay assigned, to be reassigned, while their open Access requests close and their waiting invite and their unused links to reset a password or sign in as an admin are removed. Refuses with <see cref="Refusal.UnknownPerson" />, for the
    ///     caller themselves <see cref="Refusal.CannotDeactivateYourself" /> and, while no sign-in provider is connected, for an admin without whom no active one has a password, <see cref="Refusal.LastAdminWithPassword" />.
    /// </summary>
    [Authorize]
    Task DeactivateAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Reactivates a deactivated person, who can sign in anew with the account, memberships and workspace admin standing they had; sessions from before stay ended. Changes nothing for an active
    ///     person and refuses with <see cref="Refusal.UnknownPerson" />.
    /// </summary>
    [Authorize]
    Task ReactivateAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an active person who has joined a workspace admin. Changes nothing for one who is, and refuses with <see cref="Refusal.UnknownPerson" />, <see cref="Refusal.PersonDeactivated" />,
    ///     <see cref="Refusal.PersonNotJoined" /> and, while the provider's groups are the Team source, <see cref="Refusal.WorkspaceAdminsFollowProvider" />.
    /// </summary>
    [Authorize]
    Task MakeWorkspaceAdminAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes the workspace admin role from a person, the caller too. Changes nothing for one who has none, and refuses with <see cref="Refusal.UnknownPerson" />,
    ///     <see cref="Refusal.LastWorkspaceAdmin" />, while no sign-in provider is connected and no other active admin has a password <see cref="Refusal.LastAdminWithPassword" /> and, while the provider's groups are the Team source, <see cref="Refusal.WorkspaceAdminsFollowProvider" />.
    /// </summary>
    [Authorize]
    Task RemoveWorkspaceAdminAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes another person's authenticator code without asking for it, and ends their agents, push and, at their re-checks, sessions. Refuses with <see cref="Refusal.UnknownPerson" />,
    ///     <see cref="Refusal.AuthenticatorCodeNotSet" /> and, for the caller themselves, <see cref="Refusal.CannotRemoveOwnAuthenticatorCode" />.
    /// </summary>
    [Authorize]
    Task RemoveAuthenticatorCodeAsync(long personId, CancellationToken cancellationToken);
}
