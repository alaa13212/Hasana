namespace Hasana.Server.Apis.Tests;

/// <summary>An empty request body whose sender keeps the server waiting for its end until the test ends it.</summary>
internal sealed class HeldBody : MemoryStream
{
    private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the server first reads the body.</summary>
    public Task Asked => _asked.Task;

    public void End() => _ended.TrySetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _asked.TrySetResult();
        await _ended.Task.WaitAsync(cancellationToken);
        return 0;
    }
}
