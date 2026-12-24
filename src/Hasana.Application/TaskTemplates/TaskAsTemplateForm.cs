using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>What saving a task as a Task template asks: the task, one of its projects and the template's name.</summary>
public sealed class TaskAsTemplateForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the project the template belongs to, one the task lives in.</summary>
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingTaskTemplateName)]
    public string Name { get; set; } = string.Empty;
}
