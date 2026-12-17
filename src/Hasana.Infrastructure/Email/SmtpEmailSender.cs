using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using Hasana.Application.Email;

namespace Hasana.Infrastructure.Email;

/// <summary>Sends email through the SMTP server in <see cref="EmailSettings" />.</summary>
internal sealed class SmtpEmailSender(EmailSettings settings) : IEmailSender
{
    public bool CanSend => settings.CanSend;

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!CanSend)
            throw new InvalidOperationException("Cannot send email: set Hasana__Email__SmtpHost to turn email on.");

        using SmtpClient client = new(settings.SmtpHost, settings.SmtpPort);
        client.EnableSsl = settings.ShouldUseTls;
        if (settings.SmtpUsername is not null)
            client.Credentials = new NetworkCredential(settings.SmtpUsername, settings.SmtpPassword);

        using MailMessage mail = Compose(settings.From!, message);
        await client.SendMailAsync(mail, cancellationToken);
    }

    /// <summary><paramref name="message" /> from the address <paramref name="from" />, its HTML beside its plain text.</summary>
    internal static MailMessage Compose(string from, EmailMessage message)
    {
        MailMessage mail = new(new MailAddress(from, message.SenderName, Encoding.UTF8), new MailAddress(message.To))
        {
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.Body,
            BodyEncoding = Encoding.UTF8,
        };
        if (message.Html is not null)
            mail.AlternateViews.Add(HtmlView(message));

        return mail;
    }

    private static AlternateView HtmlView(EmailMessage message)
    {
        AlternateView view = AlternateView.CreateAlternateViewFromString(message.Html!, Encoding.UTF8, MediaTypeNames.Text.Html);
        if (message.Logo is not null)
            view.LinkedResources.Add(new LinkedResource(new MemoryStream(message.Logo, false), MediaTypeNames.Image.Png) { ContentId = EmailMessage.LOGO_CONTENT_ID });

        return view;
    }
}
