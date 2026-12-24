namespace Hasana.Server.Client.Components;

/// <summary>A span of time, such as a message stays on the screen: runs <paramref name="onEnded" /> once <paramref name="length" /> has passed since it was last restarted, unless it is stopped first.</summary>
public sealed class Countdown(TimeProvider clock, TimeSpan length, Func<Task> onEnded) : IDisposable
{
    private CancellationTokenSource? _running;

    public void Dispose() => Stop();

    /// <summary>Starts the time anew.</summary>
    public void Restart()
    {
        Stop();
        _running = new CancellationTokenSource();
        _ = RunAsync(_running.Token);
    }

    /// <summary>Ends the countdown without running what follows it.</summary>
    public void Stop()
    {
        _running?.Cancel();
        _running?.Dispose();
        _running = null;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(length, clock, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await onEnded();
    }
}
