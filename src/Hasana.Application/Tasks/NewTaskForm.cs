using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What creating a task in any project asks: its name, the project and, if it has them from the start, its assignee and Due date.</summary>
public sealed class NewTaskForm
{
    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject)]
    public long? ProjectId { get; set; }

    /// <summary>Whether a task with no <see cref="AssigneeId" /> is the caller's own where they may assign themselves; nobody has it otherwise.</summary>
    public bool IsOwnWhereAllowed { get; set; }

    /// <summary>The id of the person of the owning team the task is assigned to; null for nobody picked.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>Whether a task with no <see cref="AssigneeId" /> that is not the caller's own is assigned to the owning team.</summary>
    public bool IsForTeam { get; set; }

    /// <summary>The Due date of the task; null for none.</summary>
    public DateOnly? DueDate { get; set; }
}
