using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>The label of a Template role: a place that whoever makes a project from the template fills with a person or a team, or leaves empty. It grants nothing.</summary>
[Index(nameof(ProjectTemplateId), nameof(Position))]
public sealed class ProjectTemplateRole : INamed, IPositioned
{
    public long Id { get; set; }

    public long ProjectTemplateId { get; set; }

    [StringLength(ProjectRole.MAX_LABEL_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the role stands among its template's roles, counting from 1.</summary>
    public int Position { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;
}
