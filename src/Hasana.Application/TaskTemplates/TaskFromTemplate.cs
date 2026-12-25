namespace Hasana.Application.TaskTemplates;

/// <summary>A task made from a Task template, with what the template holds that was left out of it.</summary>
public sealed record TaskFromTemplate(long TaskId, TemplateLeftOut LeftOut)
{
    /// <summary>The task and those of its subtasks that wait in an Intake or go without part of their plan, in the order of the template.</summary>
    public IReadOnlyList<DivertedTask> DivertedTasks { get; init; } = [];
}
