namespace Hasana.Application.Push;

/// <summary>Where and when a person reads their Push devices.</summary>
/// <param name="BrowserKey">The key of the calling browser; null for one without a key.</param>
public readonly record struct PushDeviceReadout(Guid? BrowserKey, DateTimeOffset Now);
