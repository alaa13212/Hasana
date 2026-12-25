using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>What making a Task template asks: its project and its name.</summary>
public sealed class NewTaskTemplateForm
{
    /// <summary>The project that gets the template, unless <see cref="ProjectTemplateId" /> is set.</summary>
    public long ProjectId { get; set; }

    /// <summary>The project template that gets it instead; null for a project.</summary>
    public long? ProjectTemplateId { get; set; }

    [ValidDisplayName(Refusal.MissingTaskTemplateName)]
    public string Name { get; set; } = string.Empty;
}
