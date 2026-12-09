namespace Hasana.Application.Email;

/// <summary>The install's outgoing email, set up by SMTP install configuration.</summary>
public interface IEmailSender
{
    /// <summary>Whether the install sends email; false when SMTP is not set up.</summary>
    bool CanSend { get; }

    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
