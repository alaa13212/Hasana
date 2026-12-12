namespace Hasana.Infrastructure.Extensions;

/// <summary>How a move finds its place in a section: the task id an item stands for, and the index taken when the move names no neighbour.</summary>
internal readonly record struct NeighbourLookup<T>(Func<T, long> IdOf, int UnnamedPlace);
