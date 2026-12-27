namespace Hasana.Server.Client.Components;

/// <summary>A change made to what is shown: how it showed before and after, and the sending of it, which fails when it is refused.</summary>
public readonly record struct MadeChange<T>(T Before, T After, Task Sending);
