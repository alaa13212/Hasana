using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.PasswordResets;

/// <summary>Password reset by email, offered only when the install sends email.</summary>
[RemoteService]
public interface IPasswordResetService
{
    /// <summary>
    ///     Emails a reset link when a password account has this email, and says nothing either way; refuses with
    ///     <see cref="Refusal.EmailNotSetUp" /> when the install sends no email, and with
    ///     <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off, whatever the email.
    /// </summary>
    [AllowAnonymous]
    Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a new password, uses up the link and starts the person's session; refuses with
    ///     <see cref="Refusal.InvalidPasswordResetLink" />, or with <see cref="Refusal.PasswordSignInOff" /> while password sign-in is off.
    /// </summary>
    [AllowAnonymous]
    Task ResetAsync(PasswordResetForm form, CancellationToken cancellationToken);
}
