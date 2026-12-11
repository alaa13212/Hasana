namespace Hasana.Application.LiveUpdates;

/// <summary>The kind and id of an item that browsers watch and that live updates name.</summary>
public readonly record struct LiveItem(LiveItemKind Kind, long Id)
{
    /// <summary>The id of <see cref="ProjectList" />, which is one list and has no id of its own.</summary>
    private const long PROJECT_LIST_ID = 0;

    /// <summary>The workspace's list of projects.</summary>
    public static LiveItem ProjectList => new(LiveItemKind.ProjectList, PROJECT_LIST_ID);

    /// <summary>The name of the group of connections watching this item.</summary>
    public string ToGroupName() => $"{Kind}:{Id}";
}
