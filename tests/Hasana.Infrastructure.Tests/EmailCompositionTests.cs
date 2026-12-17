using System.Net.Mail;
using System.Net.Mime;
using Hasana.Application.Email;
using Hasana.Infrastructure.Email;

namespace Hasana.Infrastructure.Tests;

public sealed class EmailCompositionTests
{
    [Fact]
    public void The_logo_travels_inside_the_email_beside_the_plain_text()
    {
        EmailMessage message = new("omar@alnoor.example", "Invite", "Plain")
        {
            SenderName = "Al-Noor on Hasana",
            Html = $"<img src=\"cid:{EmailMessage.LOGO_CONTENT_ID}\">",
            Logo = [1, 2, 3],
        };

        using MailMessage mail = SmtpEmailSender.Compose("hasana@alnoor.example", message);

        Assert.Equal(("Al-Noor on Hasana", "hasana@alnoor.example"), (mail.From!.DisplayName, mail.From.Address));
        Assert.Equal("Plain", mail.Body);
        AlternateView html = Assert.Single(mail.AlternateViews);
        Assert.Equal(MediaTypeNames.Text.Html, html.ContentType.MediaType);
        Assert.Equal(EmailMessage.LOGO_CONTENT_ID, Assert.Single(html.LinkedResources).ContentId);
    }
}
