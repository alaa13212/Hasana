namespace Hasana.Application.Activity;

/// <summary>One page of an item's own changes, newest first.</summary>
/// <param name="HasMore">Whether earlier entries come after <paramref name="Items" />.</param>
public sealed record ActivityPage<TEntry>(IReadOnlyList<TEntry> Items, bool HasMore);
