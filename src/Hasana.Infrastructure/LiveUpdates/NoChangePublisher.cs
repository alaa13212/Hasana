using Hasana.Application.LiveUpdates;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Publishes nothing.</summary>
internal sealed class NoChangePublisher : IChangePublisher
{
    public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) => Task.CompletedTask;
}
