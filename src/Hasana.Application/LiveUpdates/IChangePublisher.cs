namespace Hasana.Application.LiveUpdates;

/// <summary>Tells everyone watching an item that it changed.</summary>
public interface IChangePublisher
{
    /// <summary>Sends a live update naming each of <paramref name="items" />.</summary>
    Task PublishAsync(IReadOnlyList<ChangedItem> items, CancellationToken cancellationToken);
}
