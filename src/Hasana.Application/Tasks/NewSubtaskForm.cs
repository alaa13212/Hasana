using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding a subtask asks: the task it goes under, the section there, its name and, if it has them from the start, its assignee and Due date.</summary>
public sealed class NewSubtaskForm
{
    public long ParentId { get; set; }

    /// <summary>The id of the parent's section the subtask goes in; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The id of the person of the owning team the subtask is assigned to; null for nobody.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The Due date of the subtask; null for none.</summary>
    public DateOnly? DueDate { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
