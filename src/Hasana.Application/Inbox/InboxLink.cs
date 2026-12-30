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

    /// <summary>The query part that names an item whose Inbox group shows unfolded, once for each item that may lead to it.</summary>
    public const string GROUP_QUERY = "group";

    /// <summary>The query part, on the page of what a text belongs to, that names the item telling that it was replaced.</summary>
    public const string REPLACED_QUERY = "replaced";

    /// <summary>The most items of an Inbox group its address names.</summary>
    private const int MAX_OF_GROUP = 50;

    /// <summary>The address of a view of the Inbox.</summary>
    public static string PathOf(InboxView view) => $"{ROUTE}?{VIEW_QUERY}={view.ToString().ToLowerInvariant()}";

    /// <summary>The address of a view of the Inbox with what the item <paramref name="itemId" /> is about open.</summary>
    public static string PathOf(InboxView view, long itemId) => $"{PathOf(view)}&{ITEM_QUERY}={itemId.ToInvariantString()}";

    /// <summary>The address of a message that stands for the items with <paramref name="itemIds" />, which opens what the first is about.</summary>
    public static string PathOfMessage(IReadOnlyList<long> itemIds) =>
        PathOf(InboxView.All, itemIds[0]) + NamesOf(WITH_QUERY, itemIds.Skip(1));

    /// <summary>The address of the Inbox with the Inbox group unfolded that holds the first still there of the items with <paramref name="itemIds" />.</summary>
    public static string PathOfGroup(IReadOnlyList<long> itemIds) => PathOf(InboxView.All) + NamesOf(GROUP_QUERY, itemIds.Take(MAX_OF_GROUP));

    private static string NamesOf(string query, IEnumerable<long> itemIds) => string.Concat(itemIds.Select(id => $"&{query}={id.ToInvariantString()}"));
}
