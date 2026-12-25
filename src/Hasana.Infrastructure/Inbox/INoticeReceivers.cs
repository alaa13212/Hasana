using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Who gets the notices of a Notice channel that queues.</summary>
internal interface INoticeReceivers
{
    NoticeChannel Channel { get; }

    /// <summary>The ids of the receivers that get a notice now of each of the people with <paramref name="personIds" />, whatever they chose, by the person's id.</summary>
    Task<ILookup<long, long>> FindAsync(long[] personIds, CancellationToken cancellationToken);
}
