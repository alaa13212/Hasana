using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.LiveUpdates;

/// <summary>An item to watch, with when what is shown of it was read.</summary>
/// <param name="ReadAt">The clock's timestamp when that read began; null when nothing is shown of it yet.</param>
public readonly record struct ReadItem(LiveItem Item, long? ReadAt);
