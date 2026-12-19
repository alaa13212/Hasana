using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>A change publisher whose every publish stays unanswered, whatever cancels it, until the test releases it.</summary>
internal sealed class HeldChangePublisher : IChangePublisher
{
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken)
    {
        _started.TrySetResult();
        return _released.Task;
    }

    /// <summary>Waits until a publish has begun.</summary>
    public Task WaitForStartAsync(CancellationToken cancellationToken) => _started.Task.WaitAsync(WAIT_TIMEOUT, cancellationToken);

    /// <summary>Answers every publish held so far and every later one.</summary>
    public void Release() => _released.TrySetResult();
}
