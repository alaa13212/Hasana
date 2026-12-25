namespace Hasana.Infrastructure.Import;

/// <summary>A listed task and its subtasks while they are read from the crawl, each Asana task at most once and under one parent in the whole project.</summary>
internal sealed class TaskTree(BuildScope scope, StoredRawItems items, string rootGid)
{
    private readonly HashSet<string> _taken = [rootGid];

    public StoredRawItems Items => items;

    public long LoadId => scope.Source.LoadId;

    /// <summary>Whether the listed task is in Hasana already.</summary>
    public bool IsInHasana { get; init; }

    /// <summary>Takes the task <paramref name="gid" /> as a subtask of the task <paramref name="parentGid" />; false when the tree holds it already or the project has it under another parent.</summary>
    public bool Take(string gid, string parentGid)
    {
        if (_taken.Contains(gid) || (!IsInHasana && !scope.TryPlaceUnder(gid, parentGid)))
            return false;

        return _taken.Add(gid);
    }
}
