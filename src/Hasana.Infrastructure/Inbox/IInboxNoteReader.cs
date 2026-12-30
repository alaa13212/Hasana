using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Finds what people wrote with the changes Inbox items tell of.</summary>
internal interface IInboxNoteReader
{
    /// <summary>
    ///     The start of the comment, the verdict's comment, the answer to a Decision request or the reason that each of <paramref name="items" />, read with their comments and
    ///     verdicts, tells of, as the caller may read it, by the item's id; nothing for an item without any.
    /// </summary>
    Task<IReadOnlyDictionary<long, string>> ReadAsync(IReadOnlyList<InboxItem> items, CancellationToken cancellationToken);
}
