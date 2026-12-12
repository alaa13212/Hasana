using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A named group of a task's subtasks, in the order the task lists its sections.</summary>
[Index(nameof(TaskId), nameof(Position))]
public sealed class SubtaskSection : ISection, ITaskScoped
{
    public long Id { get; set; }

    /// <summary>The id of the task whose subtasks the section groups.</summary>
    public long TaskId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the section stands among its task's sections, counting from 1.</summary>
    public int Position { get; set; }

    public TaskItem Task { get; set; } = null!;
}
