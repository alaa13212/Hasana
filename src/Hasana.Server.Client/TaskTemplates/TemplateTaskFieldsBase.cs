using Hasana.Application.TaskTemplates;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>Fields about one task of a Task template that is being edited.</summary>
public abstract class TemplateTaskFieldsBase : ComponentBase
{
    /// <summary>The element id the ids of the fields start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The answers about one task of the template, which the fields change.</summary>
    [Parameter, EditorRequired]
    public TemplateTaskForm Task { get; set; } = null!;

    /// <summary>What the task can be given.</summary>
    [Parameter, EditorRequired]
    public TemplateChoices Choices { get; set; } = null!;
}
