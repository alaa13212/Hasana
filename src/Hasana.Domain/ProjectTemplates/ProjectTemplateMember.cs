using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A person who becomes a Project member of the projects made from a template.</summary>
[PrimaryKey(nameof(ProjectTemplateId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ProjectTemplateMember
{
    public long ProjectTemplateId { get; set; }

    public long PersonId { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
