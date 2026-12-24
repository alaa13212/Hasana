namespace Hasana.Application.TaskTemplates;

/// <summary>The Task templates of a project, by name, and whether the reader makes, changes and deletes them.</summary>
public sealed record ProjectTaskTemplates(TaskTemplateProject Project, bool CanChange, IReadOnlyList<TaskTemplateSummary> Templates);
