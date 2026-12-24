using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>What saving a Task template asks: everything it holds, and the version the caller changed.</summary>
public sealed class TaskTemplateForm : ICompositeForm
{
    public long TemplateId { get; set; }

    /// <summary>The version of the template the answers replace.</summary>
    public int Version { get; set; }

    [ValidDisplayName(Refusal.MissingTaskTemplateName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The task the template makes, then its subtasks, each after the one it is under.</summary>
    [MaxCount(Refusal.TooManyTemplateSubtasks, TaskTemplate.MAX_SUBTASKS + 1)]
    public List<TemplateTaskForm> Tasks { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => Tasks;

    /// <summary>The answers that keep <paramref name="template" /> as it is.</summary>
    public static TaskTemplateForm From(TaskTemplateDetail template) => new()
    {
        TemplateId = template.Id,
        Version = template.Version,
        Name = template.Name,
        Tasks = template.Tasks.Select(TemplateTaskForm.From).ToList(),
    };
}
