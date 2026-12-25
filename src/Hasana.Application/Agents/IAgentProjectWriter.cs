using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>How an agent makes projects and arranges their sections, as its person could; on the server only.</summary>
/// <remarks>Refuses a call with a list longer than its limit, before anything is held or changed, with <see cref="AgentListTooLongException" />.</remarks>
public interface IAgentProjectWriter
{
    /// <summary>
    ///     Makes a project as <see cref="IProjectService.CreateProjectAsync" /> does, or from a project template as <see cref="IProjectTemplateService.CreateProjectAsync" /> does, with all it asks or not at
    ///     all. Refuses with <see cref="Refusal.AgentPartNotWithTemplate" /> what the template sets, and with <see cref="Refusal.UnknownTemplateRole" /> roles without a template.
    /// </summary>
    Task<AgentMadeProject> CreateProjectAsync(NewAgentProject project, CancellationToken cancellationToken);

    /// <summary>Renames, adds and moves sections of a project the person may change, all or none, and answers all of its sections in order; refuses with <see cref="Refusal.UnknownSection" />.</summary>
    Task<IReadOnlyList<AgentNamed>> ChangeSectionsAsync(AgentSectionsChange change, CancellationToken cancellationToken);
}
