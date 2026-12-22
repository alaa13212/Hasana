using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A dependency as Asana holds it: the blocked task waits on the blocking one, in the way <paramref name="Type" /> says.</summary>
internal sealed record AsanaDependency(AsanaDependency.End Blocking, AsanaDependency.End Blocked, DependencyType Type)
{
    private static readonly Dictionary<string, DependencyType> TYPES = new()
    {
        ["finish_to_start"] = DependencyType.FinishToStart,
        ["start_to_start"] = DependencyType.StartToStart,
        ["finish_to_finish"] = DependencyType.FinishToFinish,
        ["start_to_finish"] = DependencyType.StartToFinish,
    };

    /// <summary>The dependencies that <paramref name="lists" /> hold of the task <paramref name="task" />, finish to start where no type was read.</summary>
    public static IReadOnlyList<AsanaDependency> ListOf(JsonObject task, DependencyLists lists)
    {
        End self = End.Of(task);
        return
        [
            .. Linked(task["dependencies"], lists.Dependencies).Select(other => new AsanaDependency(End.Of(other), self, TypeOf(other))),
            .. Linked(task["dependents"], lists.Dependents).Select(other => new AsanaDependency(self, End.Of(other), TypeOf(other))),
        ];
    }

    /// <summary>The dependency as a row of what <paramref name="source" /> brings in.</summary>
    public ImportedDependency ToRow(ImportSource source) => new()
    {
        LoadId = source.LoadId,
        SourceGid = source.Gid,
        SourceName = source.Name,
        BlockingGid = Blocking.Gid,
        BlockingName = Blocking.Name,
        BlockedGid = Blocked.Gid,
        BlockedName = Blocked.Name,
        Type = Type,
    };

    /// <summary>The tasks the task's own record names in <paramref name="named" />, each as the list read of it describes it where that names it too.</summary>
    private static IEnumerable<JsonObject> Linked(JsonNode? named, JsonArray? described)
    {
        Dictionary<string, JsonObject> byGid = described.RecordsOf().Where(other => other.GidOf() is not null).DistinctBy(other => other.GidOf()).ToDictionary(other => other.GidOf()!);
        return named.RecordsOf().Where(other => other.GidOf() is not null).Select(other => byGid.GetValueOrDefault(other.GidOf()!, other));
    }

    private static DependencyType TypeOf(JsonObject other) => TYPES.GetValueOrDefault(other["dependency_type"].AsText() ?? string.Empty, DependencyType.FinishToStart);

    /// <summary>One of the two tasks: its Asana id and its name, which is the id when Asana did not name it.</summary>
    internal readonly record struct End(string Gid, string Name)
    {
        public static End Of(JsonObject task)
        {
            string gid = task.GidOf()!;
            return new End(gid, task["name"].AsName(TaskItem.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : gid);
        }
    }
}
