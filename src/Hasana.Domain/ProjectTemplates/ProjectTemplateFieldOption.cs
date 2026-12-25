using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>One choice of a Dropdown field of a project template.</summary>
[Index(nameof(ProjectTemplateFieldId), nameof(Position))]
public sealed class ProjectTemplateFieldOption : IFieldOption
{
    public long Id { get; set; }

    public long ProjectTemplateFieldId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the option stands among its field's options, counting from 1.</summary>
    public int Position { get; set; }

    public ProjectTemplateField ProjectTemplateField { get; set; } = null!;

    /// <summary>New options with <paramref name="names" />, in that order.</summary>
    public static List<ProjectTemplateFieldOption> ListOf(IEnumerable<string> names) => names.Select((name, index) => new ProjectTemplateFieldOption { Name = name, Position = index + 1 }).ToList();
}
