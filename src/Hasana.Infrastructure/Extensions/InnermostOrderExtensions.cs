namespace Hasana.Infrastructure.Extensions;

/// <summary>Orders records of the crawl that hold others of their kind.</summary>
internal static class InnermostOrderExtensions
{
    /// <summary>
    ///     <paramref name="records" /> with each after those of them it holds, <paramref name="gidOf" /> giving the Asana id of one and <paramref name="heldBy" /> those of what it holds; records
    ///     holding each other come in either order.
    /// </summary>
    public static List<T> InnermostFirst<T>(this IReadOnlyList<T> records, Func<T, string> gidOf, Func<T, IEnumerable<string>> heldBy)
    {
        Dictionary<string, T> byGid = records.ToDictionary(gidOf);
        HashSet<string> visited = new();
        List<T> ordered = new();
        foreach (T record in records)
            Visit(record);

        return ordered;

        void Visit(T record)
        {
            if (!visited.Add(gidOf(record)))
                return;

            foreach (string gid in heldBy(record).Where(byGid.ContainsKey))
                Visit(byGid[gid]);

            ordered.Add(record);
        }
    }
}
