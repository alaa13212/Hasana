using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A named group of a project's tasks, in the order the project lists its sections.</summary>
[Index(nameof(ProjectId), nameof(Position))]
public sealed class Section : INamed, ISection, IWorkRecord
{
    public long Id { get; set; }

    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the section stands among its project's sections, counting from 1.</summary>
    public int Position { get; set; }

    public Project Project { get; set; } = null!;
}
