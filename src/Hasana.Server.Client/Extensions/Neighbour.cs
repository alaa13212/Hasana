namespace Hasana.Server.Client.Extensions;

/// <summary>The task a moved one lands beside, and whether after it; none for a section with no other task.</summary>
internal readonly record struct Neighbour(long? TaskId, bool IsAfter);
