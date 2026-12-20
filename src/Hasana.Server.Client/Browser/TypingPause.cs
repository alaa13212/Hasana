namespace Hasana.Server.Client.Browser;

/// <summary>Holds back work on typed words until the typing pauses.</summary>
internal sealed class TypingPause : IDisposable
{
    private static readonly TimeSpan LENGTH = TimeSpan.FromMilliseconds(300);

    private CancellationTokenSource? _typing;

    /// <summary>Waits out a pause; false when more was typed, or the wait was cancelled, before it ended.</summary>
    public async Task<bool> WaitAsync(TimeProvider clock)
    {
        Cancel();
        _typing = new CancellationTokenSource();
        try
        {
            await Task.Delay(LENGTH, clock, _typing.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Ends the wait under way.</summary>
    public void Cancel()
    {
        _typing?.Cancel();
        _typing?.Dispose();
        _typing = null;
    }

    public void Dispose() => Cancel();
}
