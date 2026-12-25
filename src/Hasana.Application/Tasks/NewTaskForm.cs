using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What creating a task in any project asks: its name and the project.</summary>
public sealed class NewTaskForm
{
    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingProject)]
    public long? ProjectId { get; set; }

    /// <summary>Whether the task is the caller's own where they may assign themselves; nobody has it otherwise.</summary>
    public bool IsOwnWhereAllowed { get; set; }
}
