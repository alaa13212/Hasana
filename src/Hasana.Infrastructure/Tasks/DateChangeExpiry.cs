namespace Hasana.Infrastructure.Tasks;

/// <summary>A queued end of the time a move of dates can be undone.</summary>
internal sealed record DateChangeExpiry(long DateChangeId);
