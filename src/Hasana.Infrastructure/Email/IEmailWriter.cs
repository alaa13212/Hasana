using Hasana.Application.Email;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Email;

/// <summary>Writes the emails Hasana sends, each in the language its reader gets it in.</summary>
internal interface IEmailWriter
{
    /// <summary>An invite to <see cref="InviteEmail.To" />, in the workspace default language.</summary>
    EmailMessage Invite(InviteEmail email);

    /// <summary>A password reset link for <paramref name="to" />, in their language.</summary>
    EmailMessage PasswordReset(Person to, string token);
}
