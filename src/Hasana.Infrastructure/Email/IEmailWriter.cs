using Hasana.Application.Email;

namespace Hasana.Infrastructure.Email;

/// <summary>Writes the emails Hasana sends, each in the language its reader gets it in.</summary>
internal interface IEmailWriter
{
    /// <summary>An invite to <see cref="InviteEmail.To" />, in the workspace default language.</summary>
    EmailMessage Invite(InviteEmail email);

    /// <summary>A password reset link for <see cref="PasswordResetEmail.To" />, in their language.</summary>
    EmailMessage PasswordReset(PasswordResetEmail email);
}
