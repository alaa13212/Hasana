using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Makes tasks from Task templates.</summary>
internal interface ITemplateTasks
{
    /// <summary>
    ///     Makes the task <paramref name="form" /> asks for from <paramref name="template" />, whose tasks and project are loaded and whose project the open change holds, with
    ///     its subtasks. Answers their ids, the task's first; refuses with <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task<IReadOnlyList<long>> MakeAsync(TaskTemplate template, TaskFromTemplateForm form, CancellationToken cancellationToken);
}
