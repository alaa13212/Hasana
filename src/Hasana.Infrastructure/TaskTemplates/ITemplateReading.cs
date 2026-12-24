using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Reads the tasks a Task template holds, with their parts.</summary>
internal interface ITemplateReading
{
    /// <summary>The tasks of <paramref name="template" /> as the caller sees them, their descriptions to edit too when <paramref name="canChange" />.</summary>
    Task<IReadOnlyList<TemplateTaskView>> ReadAsync(TaskTemplate template, bool canChange, CancellationToken cancellationToken);
}
