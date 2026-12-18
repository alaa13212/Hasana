namespace Hasana.Infrastructure.Import;

/// <summary>
///     The next thing a running load does: bring in the crawled project with the id <paramref name="AsanaProjectId" /> as the person who started the load, or, when it has
///     none, finish.
/// </summary>
internal readonly record struct ImportStep(long LoadId, int Slice, long StarterId, long? AsanaProjectId);
