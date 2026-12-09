using System.Net;
using System.Net.Mail;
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

        using MailMessage mail = new(settings.From!, message.To, message.Subject, message.Body);
        await client.SendMailAsync(mail, cancellationToken);
    }
}
