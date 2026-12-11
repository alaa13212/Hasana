using Hasana.Application.LiveUpdates;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Publishes nothing, for a process that serves no browsers; a host that does replaces it.</summary>
internal sealed class NoChangePublisher : IChangePublisher
{
    public Task PublishAsync(IReadOnlyList<ChangedItem> items, CancellationToken cancellationToken) => Task.CompletedTask;
}
