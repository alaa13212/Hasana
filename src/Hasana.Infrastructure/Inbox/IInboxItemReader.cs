using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Reads and words the Inbox items a person may read.</summary>
internal interface IInboxItemReader
{
    /// <summary>The Inbox items of the person of <paramref name="scope" /> about no task or tasks and projects they may read, comments that stand, a full day of a Form not deleted and Access requests for items not deleted, archived and snoozed ones too.</summary>
    IQueryable<InboxItem> ReadableBy(ReadScope scope);

    /// <summary>As <see cref="ReadableBy" />, with the items kept behind those in the Inbox.</summary>
    IQueryable<InboxItem> ReadableWithBehindBy(ReadScope scope);

    /// <summary>The items of <paramref name="items" />, all of which the reader may read, in its order, worded in the page language, else the saved one of the reader of <paramref name="reading" />.</summary>
    Task<IReadOnlyList<InboxItemView>> ReadAsync(InboxReading reading, IQueryable<InboxItem> items, CancellationToken cancellationToken);
}
