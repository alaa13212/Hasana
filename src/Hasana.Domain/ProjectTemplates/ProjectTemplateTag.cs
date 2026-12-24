using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A tag on the list of the projects made from a template.</summary>
[PrimaryKey(nameof(ProjectTemplateId), nameof(TagId))]
[Index(nameof(TagId))]
public sealed class ProjectTemplateTag
{
    public long ProjectTemplateId { get; set; }

    public long TagId { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    public Tag Tag { get; set; } = null!;
}
