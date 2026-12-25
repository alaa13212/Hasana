namespace Hasana.Application.Teams;

/// <summary>A Task template or Form that assigns tasks to a team, and the project or project template it belongs to.</summary>
public sealed record TeamUse(TeamUseKind Kind, string Name, string HolderName)
{
    /// <summary>Whether it belongs to a project template.</summary>
    public bool IsOfProjectTemplate { get; init; }
}
