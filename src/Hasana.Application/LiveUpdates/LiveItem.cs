namespace Hasana.Application.LiveUpdates;

/// <summary>The kind and id of an item that browsers watch and that live updates name.</summary>
public readonly record struct LiveItem(ChangeKind Kind, long Id)
{
    /// <summary>The workspace's list of projects.</summary>
    public static LiveItem ProjectList => new(ChangeKind.ProjectList, 0);

    /// <summary>The name of the group of connections watching this item.</summary>
    public string ToGroupName() => $"{Kind}:{Id}";
}
