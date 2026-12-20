using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>
///     A task a Date change left in conflict, whose assignee is told once the change's maker closes the offer to undo it or the offer ends; kept by the change's
///     token, so every move and shift under it shares the one set, and dropped when the change is undone.
/// </summary>
[Index(nameof(Token), nameof(TaskId), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class HeldConflict
{
    public long Id { get; set; }

    /// <summary>The token of the Date change that left the task in conflict.</summary>
    public Guid Token { get; set; }

    /// <summary>The id of the task left in conflict.</summary>
    public long TaskId { get; set; }

    public TaskItem Task { get; set; } = null!;
}
