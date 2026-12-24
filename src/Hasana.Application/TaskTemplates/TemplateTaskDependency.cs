using Hasana.Domain.Tasks;

namespace Hasana.Application.TaskTemplates;

/// <summary>A dependency of a subtask of a Task template on the one with <paramref name="BlockingKey" />, by its <see cref="TemplateTaskForm.Key" />.</summary>
public readonly record struct TemplateTaskDependency(long BlockingKey, DependencyType Type);
