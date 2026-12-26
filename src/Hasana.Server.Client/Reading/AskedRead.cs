namespace Hasana.Server.Client.Reading;

/// <summary>A <paramref name="Read" /> asked for at <paramref name="AskedAt" />, whose <paramref name="Answer" /> no call has taken.</summary>
public sealed record AskedRead(EarlyRead Read, DateTimeOffset AskedAt, Task<object?> Answer);
