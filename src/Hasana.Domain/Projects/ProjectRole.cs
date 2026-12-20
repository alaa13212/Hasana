using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;

using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>The label of free text a person is named with on a project's Overview, at most one per person; it grants nothing.</summary>
[PrimaryKey(nameof(ProjectId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class ProjectRole : IWorkRecord
{
    public const int MAX_LABEL_LENGTH = 100;

    public long ProjectId { get; set; }

    public long PersonId { get; set; }

    [StringLength(MAX_LABEL_LENGTH)] public string Label { get; set; } = string.Empty;

    public Project Project { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
