using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>What changing the description of a task in a Task template asks: the template, its saved task and the new description.</summary>
public sealed class TemplateTaskDescriptionForm : DescriptionFormBase
{
    public long TemplateId { get; set; }

    /// <summary>The id of the task within the template.</summary>
    public long TemplateTaskId { get; set; }
}
