using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>Records each change with what <paramref name="recorded" /> finds for the calling test, then has <paramref name="server" /> publish it.</summary>
internal sealed class WorldChanges(Func<RecordingChangePublisher> recorded, IChangePublisher server) : IChangePublisher
{
    public async Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken)
    {
        await recorded().PublishAsync(items, cancellationToken);
        await server.PublishAsync(items, cancellationToken);
    }
}
