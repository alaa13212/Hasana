namespace Hasana.Server.Client.Tests;

/// <summary>What a stub hands back for a watch: disposing it runs <paramref name="stop" />, which ends the watch, and disposing it again fails as it does in a browser.</summary>
internal sealed class StopWatching(Action stop) : IAsyncDisposable
{
    private bool _isStopped;

    public ValueTask DisposeAsync()
    {
        ObjectDisposedException.ThrowIf(_isStopped, this);
        _isStopped = true;
        stop();
        return ValueTask.CompletedTask;
    }
}
