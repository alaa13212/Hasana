namespace Hasana.Infrastructure.Changes;

/// <summary>What of a load to remove: all of it, or only what came from one Asana project or portfolio.</summary>
internal readonly record struct ImportRemoval(long LoadId, string? AsanaGid = null);
