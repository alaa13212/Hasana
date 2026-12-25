using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The end of a Notice channel that queues: sends to its receivers, no faster than they take it.</summary>
internal interface INoticeOutlet
{
    NoticeChannel Channel { get; }

    /// <summary>The most messages one person is sent at a time.</summary>
    int MaxAtOnce { get; }

    /// <summary>The deliveries among <paramref name="deliveries" />, all of this channel, whose receiver may be sent a message now.</summary>
    IQueryable<NoticeDelivery> Free(IQueryable<NoticeDelivery> deliveries);

    /// <summary>The query that locks the receiver with <paramref name="receiverId" /> against other senders.</summary>
    FormattableString Hold(long receiverId);

    /// <summary>The receiver with <paramref name="receiverId" />; null when it gets no notices now.</summary>
    Task<INoticeReceiver?> FindAsync(long receiverId, CancellationToken cancellationToken);

    /// <summary>Notes that the held receiver with <paramref name="receiverId" /> is about to be sent a message.</summary>
    Task NoteSendingAsync(long receiverId, CancellationToken cancellationToken);

    /// <summary>Sends nothing before <paramref name="until" />, as the other end asked when sent to the receiver with <paramref name="receiverId" />: to that receiver, or to the whole channel where one other end takes the messages of all.</summary>
    Task PauseAsync(long receiverId, DateTimeOffset until, CancellationToken cancellationToken);
}
