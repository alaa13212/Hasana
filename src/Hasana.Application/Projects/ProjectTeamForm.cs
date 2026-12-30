namespace Hasana.Application.Projects;

/// <summary>What handing a project to another owning team asks.</summary>
public sealed class ProjectTeamForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the team that owns the project from now on.</summary>
    public long TeamId { get; set; }

    /// <summary>What the caller answered about those who lose their Project role or required review; null when they were not asked.</summary>
    public StandingLossAnswer? Losses { get; set; }
}
