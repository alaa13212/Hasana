using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Projects;

/// <summary>What every Status update says, of a project or a goal: its status, title and two Rich text parts, and when it was posted.</summary>
/// <typeparam name="TValue">The statuses to pick from.</typeparam>
public abstract class StatusUpdateBase<TValue> : IStatusUpdate where TValue : struct, Enum
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    public TValue Value { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Title { get; set; } = string.Empty;

    /// <summary>The current progress as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string CurrentProgress { get; set; } = string.Empty;

    /// <summary>What is next, stored as <see cref="CurrentProgress" /> is.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string NextSteps { get; set; } = string.Empty;

    /// <summary>The id of the person who posted the update; null for an imported one that names nobody Hasana knows and for one an import made to close a goal.</summary>
    public long? AuthorId { get; set; }

    public DateTimeOffset PostedAt { get; set; }

    public bool IsEdited { get; set; }

    /// <summary>Whether the update came from Asana.</summary>
    public bool IsImported { get; set; }

    /// <summary>The person who posted the update; null as <see cref="AuthorId" /> is.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Person? Author { get; set; }
}
