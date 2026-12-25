using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A section the projects made from a template start with.</summary>
[Index(nameof(ProjectTemplateId), nameof(Position))]
public sealed class ProjectTemplateSection : INamed
{
    public long Id { get; set; }

    public long ProjectTemplateId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the section stands among its template's sections, counting from 1.</summary>
    public int Position { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;
}
