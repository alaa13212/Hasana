namespace Hasana.Infrastructure.Search;

/// <summary>A task a search found, and whether the words are in its name.</summary>
internal readonly record struct FoundTask(long Id, bool IsNamed);
