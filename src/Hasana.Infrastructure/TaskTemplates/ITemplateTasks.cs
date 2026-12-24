using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Makes tasks from Task templates.</summary>
internal interface ITemplateTasks
{
    /// <summary>
    ///     Makes the task <paramref name="form" /> asks for from <paramref name="template" />, whose project and tasks with their parts are loaded, with its subtasks. The open
    ///     change holds its project and every other that lists one of its tasks. Refuses with <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task<MadeTasks> MakeAsync(TaskTemplate template, TaskFromTemplateForm form, CancellationToken cancellationToken);
}
