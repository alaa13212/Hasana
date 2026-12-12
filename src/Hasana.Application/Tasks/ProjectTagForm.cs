namespace Hasana.Application.Tasks;

/// <summary>What taking a tag off a project's list asks.</summary>
public sealed class ProjectTagForm
{
    public long ProjectId { get; set; }

    public long TagId { get; set; }
}
