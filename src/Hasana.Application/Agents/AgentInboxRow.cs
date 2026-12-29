using Hasana.Application.Inbox;
using Hasana.Domain.Extensions;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A row of the Inbox as an agent reads it: one item, or an Inbox group with its items, the newest first. <c>ItemId</c> with <c>IsGroup</c> names the row to put it away or back.</summary>
public sealed record AgentInboxRow(long ItemId, bool IsGroup, string Text, int Count, bool IsNew, bool IsWaitingForAnswer, IReadOnlyList<AgentInboxItem> Items)
{
    /// <summary><paramref name="items" /> as rows, those of one Inbox group in one, in the order their first comes.</summary>
    public static IReadOnlyList<AgentInboxRow> ListOf(IReadOnlyList<InboxItemView> items) =>
        items.GroupBy(item => (GroupId: item.Group?.Id, LoneId: item.Group is null ? item.Id : 0))
            .Select(row => Of(row.OrderByDescending(item => item.At).ThenByDescending(item => item.Id).ToList()))
            .ToList();

    private static AgentInboxRow Of(IReadOnlyList<InboxItemView> items) => new(
        items[0].Id,
        items[0].Group is not null,
        (items[0].Group?.Text ?? items[0].Text).WithoutIsolates(),
        items.Count,
        items.Any(item => item.IsNew),
        items.Any(item => item.IsWaitingForAnswer),
        items.Select(AgentInboxItem.From).ToList());
}
