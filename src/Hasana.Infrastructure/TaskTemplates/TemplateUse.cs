namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>What is made of a template: the name of its task and the section it goes in, null for none.</summary>
internal sealed record TemplateUse(string Name, long? SectionId)
{
    /// <summary>Where the task goes as a subtask; null for a task of the project itself.</summary>
    public SubtaskPlace? Under { get; init; }

    /// <summary>The days of each task by its id in the template; null for those the template counts from today.</summary>
    public IReadOnlyDictionary<long, TaskDays>? Days { get; init; }
}
