using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What quick add asks: the project, the section if any, the task's name and, if it has them from the start, its assignee and Due date.</summary>
public sealed class QuickAddForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes in; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The Due date of a task that is the caller's own from the start; null for one that need not be.</summary>
    public DateOnly? OwnDueDate { get; set; }

    /// <summary>The id of the person of the owning team the task is assigned to; null for nobody. Not read beside an <see cref="OwnDueDate" />.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The Due date of the task whoever has it; null for none. Not read beside an <see cref="OwnDueDate" />.</summary>
    public DateOnly? DueDate { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
