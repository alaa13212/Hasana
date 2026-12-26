using Hasana.Application.DeviceCopies;

namespace Hasana.Server.Client.Offline;

/// <summary>An answer of Hasana to be stored on this device.</summary>
/// <param name="Json">The answer itself, as UTF-8 JSON.</param>
/// <param name="Names">The projects and tasks it names; null when it may name something it tells no id of.</param>
public sealed record StoredAnswer(byte[] Json, CopiedItems? Names = null);
