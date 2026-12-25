namespace Hasana.Application.Inbox;

/// <summary>A row of the Inbox: the item with <paramref name="ItemId" />, alone or, when <paramref name="IsGroup" />, with those beside it in its Inbox group that are no newer.</summary>
public sealed record InboxRowPick(long ItemId, bool IsGroup);
