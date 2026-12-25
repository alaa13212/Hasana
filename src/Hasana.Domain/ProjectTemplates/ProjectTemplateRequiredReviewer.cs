using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A person whose Approve every Work review takes in the projects made from a template.</summary>
[PrimaryKey(nameof(ProjectTemplateId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ProjectTemplateRequiredReviewer
{
    public long ProjectTemplateId { get; set; }

    public long PersonId { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
