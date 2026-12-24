using Hasana.Application.TaskTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Copies Task templates into projects.</summary>
internal interface ITemplateCopies
{
    /// <summary>Adds a copy of <paramref name="template" />, whose tasks with their parts are loaded, to <paramref name="project" />, which the open change holds, and saves it.</summary>
    Task<SavedTaskTemplate> CopyAsync(TaskTemplate template, Project project, CancellationToken cancellationToken);
}
