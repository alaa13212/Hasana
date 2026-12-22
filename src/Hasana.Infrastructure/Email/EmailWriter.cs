using System.Globalization;
using System.Net;
using System.Resources;
using System.Text;
using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Domain.Extensions;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Email;

/// <summary>Writes the emails Hasana sends, each in the language its reader gets it in.</summary>
internal sealed class EmailWriter(EmailSettings settings) : IEmailWriter
{
    /// <summary>The light mode colour of <c>Styles/input.css</c>, for a button without a brand colour.</summary>
    private const string HASANA_COLOUR = "#136a55";

    private static readonly ResourceManager STRINGS = new(typeof(EmailStrings));

    /// <summary>An invite to <see cref="InviteEmail.To" />, in the workspace default language.</summary>
    public EmailMessage Invite(InviteEmail email)
    {
        CultureInfo culture = email.Language.CreateCulture();
        string link = Link(InviteLink.PathOf(email.Token));
        return Write(new Draft(
            email.To.Email,
            string.Format(culture, Template(culture, "InviteSubject"), email.Brand.OrganisationName.Isolated()),
            string.Format(culture, Template(culture, "InviteBody"), email.To.Name.Isolated(), email.Brand.OrganisationName.Isolated(), link, InviteLink.LIFETIME.Days),
            link,
            Template(culture, "InviteButton"),
            email.Brand), culture);
    }

    /// <summary>A password reset link for <see cref="PasswordResetEmail.To" />, in their language.</summary>
    public EmailMessage PasswordReset(PasswordResetEmail email)
    {
        Person to = email.To;
        CultureInfo culture = to.Language.CreateCulture();
        string link = Link(PasswordResetLink.PathOf(email.Token));
        return Write(new Draft(
            to.Email,
            Template(culture, "PasswordResetSubject"),
            string.Format(culture, Template(culture, "PasswordResetBody"), to.Name.Isolated(), link, PasswordResetLink.LIFETIME.TotalMinutes, email.Brand.OrganisationName.Isolated()),
            link,
            Template(culture, "PasswordResetButton"),
            email.Brand), culture);
    }

    private static EmailMessage Write(Draft draft, CultureInfo culture) => new(draft.To, draft.Subject, draft.Body)
    {
        SenderName = string.Format(culture, Template(culture, "SenderName"), draft.Brand.OrganisationName.Isolated()),
        Html = Html(draft, culture),
        Logo = draft.Brand.Logo,
    };

    /// <summary>The draft's paragraphs as HTML under the logo and name, with a button where the link stands alone.</summary>
    private static string Html(Draft draft, CultureInfo culture)
    {
        EmailBrand brand = draft.Brand;
        string direction = culture.TextInfo.IsRightToLeft ? "rtl" : "ltr";
        string name = WebUtility.HtmlEncode(brand.OrganisationName);
        StringBuilder html = new($"<!DOCTYPE html><html lang=\"{culture.TwoLetterISOLanguageName}\" dir=\"{direction}\"><body style=\"font-family:sans-serif;line-height:1.5\">");
        if (brand.Logo is not null)
            html.Append($"<p><img src=\"cid:{EmailMessage.LOGO_CONTENT_ID}\" alt=\"\" style=\"max-height:48px;max-width:240px\"></p>");

        html.Append($"<p style=\"font-size:1.25rem;font-weight:bold\"><bdi>{name}</bdi></p>");
        foreach (string paragraph in draft.Body.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
            html.Append(paragraph.Trim() == draft.Link ? Button(draft, brand.Colour) : $"<p>{WebUtility.HtmlEncode(paragraph.Trim())}</p>");

        return html.Append("</body></html>").ToString();
    }

    private static string Button(Draft draft, string? colour)
    {
        BrandColour background = BrandColour.Parse(colour ?? HASANA_COLOUR)!.Value;
        string link = WebUtility.HtmlEncode(draft.Link);
        return $"<p><a href=\"{link}\" style=\"display:inline-block;padding:10px 20px;border-radius:6px;text-decoration:none;" +
               $"background:{background.Hex};color:{background.TextColour().Hex}\">{WebUtility.HtmlEncode(draft.ButtonText)}</a></p>" +
               $"<p dir=\"ltr\" style=\"font-size:0.8rem;word-break:break-all\">{link}</p>";
    }

    private static string Template(CultureInfo culture, string key) =>
        STRINGS.GetString(key, culture) ?? throw new InvalidOperationException($"EmailStrings has no {key}.");

    private string Link(string path)
    {
        Uri publicUrl = settings.PublicUrl ?? throw new InvalidOperationException("Set Hasana__Email__PublicUrl to link to Hasana from emails.");
        return $"{publicUrl.AbsoluteUri.TrimEnd('/')}/{path}";
    }

    /// <summary>An email before it is written: its plain text, the link in it, the words on that link's button and the branding.</summary>
    private sealed record Draft(string To, string Subject, string Body, string Link, string ButtonText, EmailBrand Brand);
}
