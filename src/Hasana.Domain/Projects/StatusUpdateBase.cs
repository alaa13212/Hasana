using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Projects;

/// <summary>What every Status update says, of a project or a goal: its status, title and two Rich text parts, and when it was posted.</summary>
/// <typeparam name="TValue">The statuses to pick from.</typeparam>
public abstract class StatusUpdateBase<TValue> : IStatusUpdate where TValue : struct, Enum
{
    public long Id { get; set; }

    public TValue Value { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Title { get; set; } = string.Empty;

    /// <summary>The current progress as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string CurrentProgress { get; set; } = string.Empty;

    /// <summary>What is next, stored as <see cref="CurrentProgress" /> is.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string NextSteps { get; set; } = string.Empty;

    public DateTimeOffset PostedAt { get; set; }

    public bool IsEdited { get; set; }
}
