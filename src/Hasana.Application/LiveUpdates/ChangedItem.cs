namespace Hasana.Application.LiveUpdates;

/// <summary>The identity of an item that changed; a live update carries nothing else, so whoever shows the item refetches it through the API.</summary>
public readonly record struct ChangedItem(ChangeKind Kind, long Id)
{
    /// <summary>The name of the group of connections watching this item.</summary>
    public string ToGroupName() => $"{Kind}:{Id}";
}
