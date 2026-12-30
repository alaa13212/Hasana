namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for watches that may not have begun yet.</summary>
internal static class WatchExtensions
{
    /// <summary>Ends <paramref name="watch" /> as soon as it has begun, which may be never.</summary>
    public static async Task StopAsync(this Task<IAsyncDisposable> watch) => await (await watch).DisposeAsync();
}
