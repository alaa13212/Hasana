namespace Hasana.Infrastructure.Inbox;

/// <summary>Where a Notice channel sends the messages for one person.</summary>
internal interface INoticeReceiver
{
    /// <summary>Whether its messages may name work that not everyone in the workspace may read.</summary>
    bool CanNamePrivateWork { get; }

    /// <summary>Sends <paramref name="message" />; answers the trouble the other end had, null once the message is taken or will never be.</summary>
    Task<SendingTrouble?> SendAsync(NoticeMessage message, CancellationToken cancellationToken);
}
