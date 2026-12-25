using Hasana.Domain.Extensions;

namespace Hasana.Application.Inbox;

/// <summary>The addresses of the Inbox.</summary>
public static class InboxLink
{
    public const string ROUTE = "/inbox";

    public const string VIEW_QUERY = "view";

    public const string ITEM_QUERY = "item";

    /// <summary>The query part that names another item a message about the opened one stands for, once for each.</summary>
    public const string WITH_QUERY = "with";

    /// <summary>The query part that names an item whose Inbox group shows unfolded.</summary>
    public const string GROUP_QUERY = "group";

    /// <summary>The address of a view of the Inbox.</summary>
    public static string PathOf(InboxView view) => $"{ROUTE}?{VIEW_QUERY}={view.ToString().ToLowerInvariant()}";

    /// <summary>The address of a view of the Inbox with what the item <paramref name="itemId" /> is about open.</summary>
    public static string PathOf(InboxView view, long itemId) => $"{PathOf(view)}&{ITEM_QUERY}={itemId.ToInvariantString()}";

    /// <summary>The address of a message that stands for the items with <paramref name="itemIds" />, which opens what the first is about.</summary>
    public static string PathOfMessage(IReadOnlyList<long> itemIds) =>
        PathOf(InboxView.All, itemIds[0]) + string.Concat(itemIds.Skip(1).Select(id => $"&{WITH_QUERY}={id.ToInvariantString()}"));

    /// <summary>The address of the Inbox with the Inbox group that holds the item <paramref name="itemId" /> unfolded.</summary>
    public static string PathOfGroup(long itemId) => $"{PathOf(InboxView.All)}&{GROUP_QUERY}={itemId.ToInvariantString()}";
}
