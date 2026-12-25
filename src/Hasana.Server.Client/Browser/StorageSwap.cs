namespace Hasana.Server.Client.Browser;

/// <summary>A change of what the browser stores under a key.</summary>
/// <param name="Expected">What has to stand there.</param>
/// <param name="Next">What replaces it; null to remove it.</param>
public sealed record StorageSwap(string Key, string Expected, string? Next);
