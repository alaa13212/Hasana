using Hasana.Application.Email;

namespace Hasana.Server.Apis.Tests;

/// <summary>Sends each email to the outbox that <paramref name="outbox" /> finds for the calling test.</summary>
internal sealed class WorldEmail(Func<Outbox> outbox) : IEmailSender
{
    public bool CanSend => true;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) => outbox().SendAsync(message, cancellationToken);
}
