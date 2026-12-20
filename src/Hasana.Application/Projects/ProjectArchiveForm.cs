namespace Hasana.Application.Projects;

/// <summary>What archiving or unarchiving a project asks: the project and whether it is archived from now on.</summary>
public sealed class ProjectArchiveForm
{
    public long ProjectId { get; set; }

    public bool IsArchived { get; set; }
}
