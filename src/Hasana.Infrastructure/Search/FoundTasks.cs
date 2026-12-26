namespace Hasana.Infrastructure.Search;

/// <summary>The ids of the tasks a search shows, in order, and how many tasks it finds in all.</summary>
internal readonly record struct FoundTasks(long[] ShownIds, int Total);
