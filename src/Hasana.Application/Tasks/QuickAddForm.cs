using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What quick add asks: the project, the section if any, the task's name and, for a task of the caller's own, its Due date.</summary>
public sealed class QuickAddForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes in; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The Due date of a task that is the caller's own from the start; null for a task with no date that nobody is assigned.</summary>
    public DateOnly? OwnDueDate { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
