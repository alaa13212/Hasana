namespace Hasana.Domain.Import;

/// <summary>A row a load of the Raw crawl added, which remembers the load and the Asana record it was made from.</summary>
public interface IImported
{
    /// <summary>The id of the load that added the row; null for a row made in Hasana.</summary>
    long? ImportLoadId { get; set; }

    /// <summary>The Asana id of the record the row was made from; null for a row made in Hasana.</summary>
    string? AsanaGid { get; set; }

    /// <summary>The load that added the row.</summary>
    ImportLoad? ImportLoad { get; set; }
}
