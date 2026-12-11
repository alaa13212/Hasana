namespace Hasana.Infrastructure.RichText;

/// <summary>
///     What a <c>hasana:</c> link shows now: the item's current text and, when the app has a page for it, that page's address.
///     A private item has no address and only a kind's generic text, so it reveals nothing about its target.
/// </summary>
internal readonly record struct LinkedItem(string Text, string? Address, bool IsPrivate = false)
{
    /// <summary>The stand-in for an item the reader may not read or that does not exist, showing only <paramref name="text" />.</summary>
    public static LinkedItem Private(string text) => new(text, null, true);
}
