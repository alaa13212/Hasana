using Hasana.Domain.Extensions;

namespace Hasana.Application.Inbox;

/// <summary>The addresses of the Inbox.</summary>
public static class InboxLink
{
    public const string ROUTE = "/inbox";

    public const string VIEW_QUERY = "view";

    public const string ITEM_QUERY = "item";

    /// <summary>The name of the view of every queue at once.</summary>
    public const string ALL_VIEW = "all";

    /// <summary>The address that opens the item with <paramref name="itemId" /> among every queue's.</summary>
    public static string PathOf(long itemId) => $"{ROUTE}?{VIEW_QUERY}={ALL_VIEW}&{ITEM_QUERY}={itemId.ToInvariantString()}";
}
