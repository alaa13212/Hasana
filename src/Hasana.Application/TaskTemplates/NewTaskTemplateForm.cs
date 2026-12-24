using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>What making a Task template asks: its project and its name.</summary>
public sealed class NewTaskTemplateForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingTaskTemplateName)]
    public string Name { get; set; } = string.Empty;
}
