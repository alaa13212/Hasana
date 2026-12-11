using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What quick add asks: the project, the section if any, and the task's name.</summary>
public sealed class QuickAddForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the section the task goes in; null for no section.</summary>
    public long? SectionId { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;
}
