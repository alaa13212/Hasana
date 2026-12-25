namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>What a Task template belongs to: a project or a project template.</summary>
internal readonly record struct TaskTemplateHome(long? ProjectId, long? ProjectTemplateId);
