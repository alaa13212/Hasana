namespace Hasana.Infrastructure.Import;

/// <summary>What a load brings in: the id of the load, and the Asana id and the name of the project or portfolio it makes.</summary>
internal readonly record struct ImportSource(long LoadId, string Gid, string Name)
{
    /// <summary>The whole load with the id <paramref name="loadId" />, no one project of it.</summary>
    public static ImportSource OfWhole(long loadId) => new(loadId, string.Empty, string.Empty);
}
