using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>A Task template as a list shows it: its own name, the name of the task it makes and how many subtasks that task has at any depth.</summary>
public sealed record TaskTemplateSummary(long Id, string Name, string TaskName, int SubtaskCount) : INamed
{
    /// <summary>The summary of a Task template, as the database reads it.</summary>
    public static readonly Expression<Func<TaskTemplate, TaskTemplateSummary>> FROM_TEMPLATE = template =>
        new TaskTemplateSummary(template.Id, template.Name, template.Tasks.Where(task => task.Depth == 0).Select(task => task.Name).FirstOrDefault()!, template.Tasks.Count - 1);
}
