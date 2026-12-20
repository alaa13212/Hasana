namespace Hasana.Server.Client.Tests;

/// <summary>What a stub hands back for a watch: disposing it runs <paramref name="stop" />, which ends the watch.</summary>
internal sealed class StopWatching(Action stop) : IAsyncDisposable
{
    public ValueTask DisposeAsync()
    {
        stop();
        return ValueTask.CompletedTask;
    }
}
