using Hasana.Application.Reviews;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Reads and saves what the tasks of a Task template expect.</summary>
internal interface ITemplateExpected
{
    /// <summary>What the caller picks from for an Expected deliverable of <paramref name="template" />, whose project, or project template with its roles, is loaded.</summary>
    Task<ExpectedDeliverableOptions> ReadOptionsAsync(TaskTemplate template, CancellationToken cancellationToken);

    /// <summary>
    ///     Has each of <paramref name="tasks" /> of <paramref name="template" />, loaded as for <see cref="ReadOptionsAsync" /> and the tasks with their parts, expect what its form says. Refuses a kind or an
    ///     approver that an item does not have yet and the options, the task's assignee left out, do not offer, and an item with neither a name nor a kind that had one.
    /// </summary>
    Task SaveAsync(TaskTemplate template, IReadOnlyList<(TemplateTaskForm Wanted, TaskTemplateTask Task)> tasks, CancellationToken cancellationToken);
}
