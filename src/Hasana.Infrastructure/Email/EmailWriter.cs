using System.Globalization;
using System.Resources;
using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Email;

/// <summary>Writes the emails Hasana sends, each in the language its reader gets it in.</summary>
internal sealed class EmailWriter(EmailSettings settings) : IEmailWriter
{
    private static readonly ResourceManager STRINGS = new(typeof(EmailStrings));

    /// <summary>An invite to <see cref="InviteEmail.To" />, in the workspace default language.</summary>
    public EmailMessage Invite(InviteEmail email)
    {
        CultureInfo culture = email.Language.CreateCulture();
        return new EmailMessage(
            email.To.Email,
            string.Format(culture, Template(culture, "InviteSubject"), email.OrganisationName),
            string.Format(culture, Template(culture, "InviteBody"),
                email.To.Name, email.OrganisationName, Link(InviteLink.PathOf(email.Token)), InviteLink.LIFETIME.Days));
    }

    /// <summary>A password reset link for <paramref name="to" />, in their language.</summary>
    public EmailMessage PasswordReset(Person to, string token)
    {
        CultureInfo culture = to.Language.CreateCulture();
        return new EmailMessage(
            to.Email,
            Template(culture, "PasswordResetSubject"),
            string.Format(culture, Template(culture, "PasswordResetBody"),
                to.Name, Link(PasswordResetLink.PathOf(token)), PasswordResetLink.LIFETIME.TotalMinutes));
    }

    private static string Template(CultureInfo culture, string key) =>
        STRINGS.GetString(key, culture) ?? throw new InvalidOperationException($"EmailStrings has no {key}.");

    private string Link(string path)
    {
        Uri publicUrl = settings.PublicUrl ?? throw new InvalidOperationException("Set Hasana__Email__PublicUrl to link to Hasana from emails.");
        return $"{publicUrl.AbsoluteUri.TrimEnd('/')}/{path}";
    }
}
