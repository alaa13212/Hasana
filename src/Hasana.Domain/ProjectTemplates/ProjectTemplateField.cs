using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A Custom field the projects made from a template start with; no two fields of a template share a name, ignoring case.</summary>
[Index(nameof(ProjectTemplateId), nameof(Position))]
public sealed class ProjectTemplateField
{
    public long Id { get; set; }

    public long ProjectTemplateId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>Where the field stands among its template's fields, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>The names of a Dropdown field's options, in the order they are offered; empty for the other kinds.</summary>
    public string[] OptionNames { get; set; } = [];

    public ProjectTemplate ProjectTemplate { get; set; } = null!;
}
