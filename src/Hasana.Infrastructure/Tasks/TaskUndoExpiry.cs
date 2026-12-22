namespace Hasana.Infrastructure.Tasks;

/// <summary>A queued end of the time a task change under <paramref name="Token" /> can be undone.</summary>
internal sealed record TaskUndoExpiry(Guid Token);
