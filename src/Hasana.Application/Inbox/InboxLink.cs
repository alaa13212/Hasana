using Hasana.Domain.Extensions;

namespace Hasana.Application.Inbox;

/// <summary>The addresses of the Inbox.</summary>
public static class InboxLink
{
    public const string ROUTE = "/inbox";

    public const string VIEW_QUERY = "view";

    public const string ITEM_QUERY = "item";

    /// <summary>The address of a view of the Inbox.</summary>
    public static string PathOf(InboxView view) => $"{ROUTE}?{VIEW_QUERY}={view.ToString().ToLowerInvariant()}";

    /// <summary>The address of a view of the Inbox with what the item <paramref name="itemId" /> is about open.</summary>
    public static string PathOf(InboxView view, long itemId) => $"{PathOf(view)}&{ITEM_QUERY}={itemId.ToInvariantString()}";
}
