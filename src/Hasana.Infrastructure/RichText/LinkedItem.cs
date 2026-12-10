namespace Hasana.Infrastructure.RichText;

/// <summary>What a <c>hasana:</c> link shows now: the item's current text and, when the app has a page for it, that page's address.</summary>
internal readonly record struct LinkedItem(string Text, string? Address);
