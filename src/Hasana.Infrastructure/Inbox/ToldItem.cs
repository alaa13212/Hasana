using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What an item in the Inbox is told as: itself or one kept behind it, and its sentence.</summary>
internal sealed record ToldItem(InboxItem Item, string Sentence)
{
    /// <summary>The id of the item in the Inbox.</summary>
    public long ShownId => Item.InFrontId ?? Item.Id;

    /// <summary>Whether a message tells of it without the name of what it is about or any of its words.</summary>
    public bool IsPrivate { get; init; }

    public bool IsBehind => Item.InFrontId is not null;

    public NoticeWeight Weight => NoticeFacts.WeightOf(Item.Kind, Item.Queue);
}
