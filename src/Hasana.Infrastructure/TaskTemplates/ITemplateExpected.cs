using Hasana.Application.Refusals;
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
    ///     Has each of <paramref name="tasks" /> of <paramref name="template" />, loaded as for <see cref="ReadOptionsAsync" /> and the tasks with their parts, expect what its form says. A kind or an
    ///     approver that an item does not have yet is refused with <see cref="Refusal.UnknownDeliverableKind" />, <see cref="Refusal.ReviewReviewerNotAllowed" /> or
    ///     <see cref="Refusal.UnknownTemplateRole" /> unless the options offer it.
    /// </summary>
    Task SaveAsync(TaskTemplate template, IReadOnlyList<(TemplateTaskForm Wanted, TaskTemplateTask Task)> tasks, CancellationToken cancellationToken);
}
