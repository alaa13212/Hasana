namespace Hasana.Infrastructure.Import;

/// <summary>What a load brings in, or its Import report tells of: the id of the load, and the Asana id and the name of the project, portfolio, goal or project template, both empty for the whole load.</summary>
internal readonly record struct ImportSource(long LoadId, string Gid, string Name)
{
    /// <summary>The whole load with the id <paramref name="loadId" />, no one project, portfolio, goal or project template of it.</summary>
    public static ImportSource OfWhole(long loadId) => new(loadId, string.Empty, string.Empty);
}
