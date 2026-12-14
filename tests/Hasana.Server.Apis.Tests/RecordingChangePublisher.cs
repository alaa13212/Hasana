using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>A change publisher that records every published live item for tests.</summary>
internal sealed class RecordingChangePublisher : IChangePublisher
{
    private static readonly TimeSpan WAIT_TIMEOUT = TimeSpan.FromSeconds(30);

    private readonly List<LiveItem> _items = new();
    private readonly List<(Func<IReadOnlyList<LiveItem>, bool> Predicate, TaskCompletionSource Ready)> _waiters = new();

    public IReadOnlyList<LiveItem> Items
    {
        get
        {
            lock (_items)
                return _items.ToList();
        }
    }

    public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken)
    {
        lock (_items)
        {
            _items.AddRange(items);
            IReadOnlyList<LiveItem> snapshot = _items.ToList();
            for (int index = _waiters.Count - 1; index >= 0; index--)
            {
                if (!_waiters[index].Predicate(snapshot))
                    continue;

                _waiters[index].Ready.TrySetResult();
                _waiters.RemoveAt(index);
            }
        }

        return Task.CompletedTask;
    }

    public Task WaitForAsync(Func<IReadOnlyList<LiveItem>, bool> predicate, CancellationToken cancellationToken)
    {
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_items)
        {
            if (predicate(_items))
                return Task.CompletedTask;

            _waiters.Add((predicate, ready));
        }

        return ready.Task.WaitAsync(WAIT_TIMEOUT, cancellationToken);
    }
}
