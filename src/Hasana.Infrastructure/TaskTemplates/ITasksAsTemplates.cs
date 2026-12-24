using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Reads tasks as what a Task template would hold of them.</summary>
internal interface ITasksAsTemplates
{
    /// <summary>
    ///     A template of the project with <paramref name="projectId" />, not added, that holds what the caller may read of <paramref name="task" /> and its subtasks, each under the id of the task it
    ///     is from; refuses with <see cref="Refusal.TooManyTemplateSubtasks" />.
    /// </summary>
    Task<TaskTemplate> ReadAsync(TaskItem task, long projectId, CancellationToken cancellationToken);
}
