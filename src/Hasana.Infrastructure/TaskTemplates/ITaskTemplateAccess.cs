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
    ///     Refuses with <see cref="Refusal.TaskTemplateChangeNotForAgents" />, <see cref="Refusal.UnknownTaskTemplate" />, and <see cref="Refusal.ProjectChangeNotAllowed" /> or
    ///     <see cref="Refusal.ProjectTemplateChangeNotAllowed" /> unless the caller may change the template with <paramref name="templateId" />.
    /// </summary>
    Task RequireChangeAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>What a template belongs to; refuses with <see cref="Refusal.UnknownTaskTemplate" /> unless the caller may read that.</summary>
    Task<TaskTemplateHome> FindHomeAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>The id of the project of a template; refuses with <see cref="Refusal.UnknownTaskTemplate" /> unless it belongs to one the caller may read.</summary>
    Task<long> FindProjectIdAsync(long templateId, CancellationToken cancellationToken);
}
