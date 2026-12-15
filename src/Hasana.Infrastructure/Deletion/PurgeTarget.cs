namespace Hasana.Infrastructure.Deletion;

/// <summary>A deleted item to purge, with the moment it has to have been deleted at or before; any moment when none.</summary>
internal readonly record struct PurgeTarget(long Id, DateTimeOffset? OlderThan);
