namespace Hasana.Server.Client.Offline;

/// <summary>An answer of Hasana as it is stored on this device.</summary>
/// <param name="At">When Hasana gave it.</param>
/// <param name="Json">The answer itself.</param>
public sealed record StoredCopy(DateTimeOffset At, string Json);
