namespace Hasana.Application.Import;

/// <summary>A row of the mapping that sends something of Asana to a Hasana team.</summary>
public interface ITeamMappingRow
{
    long Id { get; }

    /// <summary>The name in Asana of what the row sends.</summary>
    string Name { get; }

    /// <summary>The id of the Hasana team it goes to; null for none yet.</summary>
    long? TeamId { get; }

    string? TeamName { get; }

    /// <summary>Whether Asana did not share it with the latest crawl.</summary>
    bool IsUnavailable { get; }
}
