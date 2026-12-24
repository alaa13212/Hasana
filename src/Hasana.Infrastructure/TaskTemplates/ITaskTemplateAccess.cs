using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>What the caller may do with Task templates.</summary>
internal interface ITaskTemplateAccess
{
    /// <summary>Whether the caller may change the templates of <paramref name="project" />.</summary>
    Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Refuses an agent with <see cref="Refusal.TaskTemplateChangeNotForAgents" />.</summary>
    void RequirePerson();

    /// <summary>
    ///     Refuses with <see cref="Refusal.TaskTemplateChangeNotForAgents" />, <see cref="Refusal.UnknownTaskTemplate" /> or <see cref="Refusal.ProjectChangeNotAllowed" />
    ///     unless the caller may change the template with <paramref name="templateId" />.
    /// </summary>
    Task RequireChangeAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>The id of the project of a template; refuses with <see cref="Refusal.UnknownTaskTemplate" /> unless the caller may read the project.</summary>
    Task<long> FindProjectIdAsync(long templateId, CancellationToken cancellationToken);
}
