namespace Hasana.Infrastructure.Activity;

/// <summary>Two lists to turn one into the other, with how many items may differ before the search for the fewest steps gives up.</summary>
internal readonly record struct Comparison<T>(IReadOnlyList<T> Before, IReadOnlyList<T> After, int MaxEdits);
