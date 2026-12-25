namespace Hasana.Application.Inbox;

/// <summary>
///     A row of the Inbox: the item with <paramref name="ItemId" />, which leaves its Inbox group for good when put away or back, or, when <paramref name="IsGroup" />, the item with
///     those beside it in its Inbox group that are no newer and put away as it is, if it is, which stay one group.
/// </summary>
public sealed record InboxRowPick(long ItemId, bool IsGroup);
