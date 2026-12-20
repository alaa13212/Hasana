namespace Hasana.Application.Projects;

/// <summary>What naming a project's owner asks.</summary>
public sealed class ProjectOwnerForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the person; null for no owner.</summary>
    public long? PersonId { get; set; }
}
