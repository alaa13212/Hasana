using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A named value the tasks of one project may carry, such as Story points; no two fields of a project share a name, ignoring case.</summary>
[Index(nameof(ProjectId), nameof(Position))]
public sealed class CustomField : IWorkRecord, IValueField<CustomFieldOption>
{
    public const int MAX_TEXT_LENGTH = 2000;
    public const int MAX_PER_PROJECT = 100;

    /// <summary>The most options one Dropdown offers.</summary>
    public const int MAX_OPTIONS = 500;

    public long Id { get; set; }

    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>Where the field stands on its project's list, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>Whether the field was taken off its project's list, so no task offers it.</summary>
    public bool IsOffList { get; set; }

    public Project Project { get; set; } = null!;

    /// <summary>The options of a Dropdown field, in the order they are offered; empty for the other kinds.</summary>
    public List<CustomFieldOption> Options { get; set; } = new();
}
