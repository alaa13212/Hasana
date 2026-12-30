using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.PasswordResets;

/// <summary>Password reset with a link, emailed when the install sends email or copied by a workspace admin who passes it on.</summary>
[RemoteService]
public interface IPasswordResetService
{
    /// <summary>
    ///     Queues the email of a reset link to the password account with this email, and says nothing of whether there is one; none is sent while another is on its way or, emailed less than
    ///     <see cref="PasswordResetLink.RESEND_WAIT" /> ago, is unused, nor when the sign-in provider last gave another email for the person. Refuses with <see cref="Refusal.EmailNotSetUp" /> when the install sends no email, and with
    ///     <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, whatever the email.
    /// </summary>
    [AllowAnonymous]
    Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a reset link for the person with <paramref name="personId" />, in place of any they had, for the workspace admin asking to pass on, and lists that in the change list. It works as an emailed one does, while that admin
    ///     stays an active workspace admin. Refuses with <see cref="Refusal.NotWorkspaceAdmin" />, <see cref="Refusal.UnknownPerson" />, <see cref="Refusal.PersonDeactivated" />, <see cref="Refusal.NoPasswordAccount" />,
    ///     <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off and, for a person whom only the sign-in provider signs in, <see cref="Refusal.ProviderSignInNeeded" />.
    /// </summary>
    [Authorize]
    [SecretAnswer]
    Task<CopiedPasswordResetLink> CopyLinkAsync(long personId, CancellationToken cancellationToken);

    /// <summary>
    ///     What the reset link with <paramref name="token" /> shows, leaving it unused; refuses with <see cref="Refusal.InvalidPasswordResetLink" /> when it no longer works, and with
    ///     <see cref="Refusal.PersonDeactivated" /> for a deactivated person.
    /// </summary>
    [AllowAnonymous]
    Task<PasswordResetDetails> OpenAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a new password, uses up the link and starts or keeps the person's session here, ending their agents, push in other browsers and, at their re-checks, other sessions.
    ///     Starts none for a person with an authenticator code, nor where only the sign-in provider signs them in now. Refuses with <see cref="Refusal.InvalidPasswordResetLink" />, or with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off.
    /// </summary>
    [AllowAnonymous]
    Task<SavedPassword> ResetAsync(PasswordResetForm form, CancellationToken cancellationToken);
}
