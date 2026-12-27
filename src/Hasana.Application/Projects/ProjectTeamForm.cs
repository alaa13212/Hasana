namespace Hasana.Application.Projects;

/// <summary>What handing a project to another owning team asks.</summary>
public sealed class ProjectTeamForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the team that owns the project from now on.</summary>
    public long TeamId { get; set; }
}
