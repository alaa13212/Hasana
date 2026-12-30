namespace Hasana.Application.HomePages;

/// <summary>How many active projects a team has.</summary>
public sealed class TeamProjectCounts
{
    public long TeamId { get; init; }

    public int Active { get; init; }

    /// <summary>How many of the projects counted the reader cannot read.</summary>
    public int Hidden { get; init; }
}
