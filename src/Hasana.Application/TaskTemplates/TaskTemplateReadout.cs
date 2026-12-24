namespace Hasana.Application.TaskTemplates;

/// <summary>What a Task template's page shows besides what the template itself holds.</summary>
public sealed record TaskTemplateReadout(IReadOnlyList<TemplateTaskView> Tasks, bool CanChange);
