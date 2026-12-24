using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.TaskTemplates;

/// <summary>What making a task from a Task template asks: the template, the task's name and the section it goes in.</summary>
public sealed class TaskFromTemplateForm
{
    public long TemplateId { get; set; }

    [RequiredText(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the section the task goes in; null for no section.</summary>
    public long? SectionId { get; set; }
}
