using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Import;

/// <summary>Makes the tags the crawled tasks carry and lists them in the projects; the tags it makes stay with the load.</summary>
internal interface IImportTags
{
    /// <summary>The ids of the tags by their Asana ids that are known so far.</summary>
    IReadOnlyDictionary<string, long> TagIds { get; }

    /// <summary>
    ///     Finds or makes the tags that <paramref name="nodes" /> and their subtasks carry: a tag already made for the Asana tag, else the one
    ///     with the same name ignoring case, else a new one of the load with the id <paramref name="loadId" />, in the colour nearest the Asana tag's.
    /// </summary>
    Task EnsureAsync(long loadId, IReadOnlyList<TaskNode> nodes, CancellationToken cancellationToken);

    /// <summary>The listings of <paramref name="nodes" /> tags in the project with the id <paramref name="projectId" /> that it does not list yet.</summary>
    IEnumerable<ProjectTag> ListIn(long projectId, IReadOnlyList<TaskNode> nodes);
}
