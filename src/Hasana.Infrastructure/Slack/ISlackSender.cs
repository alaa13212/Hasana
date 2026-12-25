using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Slack;

/// <summary>Sends messages to Slack links.</summary>
internal interface ISlackSender
{
    /// <summary>Sends <paramref name="message" /> through <paramref name="link" />, and stops it, or all of them, when Slack refuses; answers the trouble Slack had, null for none.</summary>
    Task<SendingTrouble?> SendAsync(OpenSlackLink link, NoticeMessage message, CancellationToken cancellationToken);
}
