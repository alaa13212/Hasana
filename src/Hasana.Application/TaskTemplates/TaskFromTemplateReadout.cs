namespace Hasana.Application.TaskTemplates;

/// <summary>What was left out of a task made from a Task template, and which of its tasks did not go as planned, in the order of the template.</summary>
public readonly record struct TaskFromTemplateReadout(TemplateLeftOut LeftOut, IReadOnlyList<DivertedTask> DivertedTasks);
