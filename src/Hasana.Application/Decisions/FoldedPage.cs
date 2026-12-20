namespace Hasana.Application.Decisions;

/// <summary>The first pages of decisions a folded part of a list shows, how many there are in all, and whether more pages follow.</summary>
/// <param name="Count">How many pass the query, however many <paramref name="Items" /> holds.</param>
public sealed record FoldedPage<T>(IReadOnlyList<T> Items, int Count, bool HasMore);
