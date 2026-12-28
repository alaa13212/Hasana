using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.PasswordResets;

/// <summary>Password reset by email, offered only when the install sends email.</summary>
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
    ///     Sets a new password, uses up the link and starts or keeps the person's session here, ending their agents, push in other browsers and, at their re-checks, other sessions.
    ///     Starts none for a person with an authenticator code, nor where only the sign-in provider signs them in now. Refuses with <see cref="Refusal.InvalidPasswordResetLink" />, or with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off.
    /// </summary>
    [AllowAnonymous]
    Task<SavedPassword> ResetAsync(PasswordResetForm form, CancellationToken cancellationToken);
}
