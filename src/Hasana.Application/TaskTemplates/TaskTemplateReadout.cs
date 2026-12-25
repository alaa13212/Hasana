namespace Hasana.Application.TaskTemplates;

/// <summary>What a Task template's page shows besides what the template itself holds.</summary>
public sealed record TaskTemplateReadout(IReadOnlyList<TemplateTaskView> Tasks, bool CanChange)
{
    /// <summary>What the project template it belongs to has for its tasks; null for a template of a project.</summary>
    public TemplateOwnLists? Own { get; init; }
}
