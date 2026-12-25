using Hasana.Application.TaskTemplates;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Copies Task templates into projects and project templates.</summary>
internal interface ITemplateCopies
{
    /// <summary>Adds a copy of <paramref name="template" />, whose tasks with their parts are loaded, to <paramref name="project" />, which the open change holds, and saves it.</summary>
    Task<SavedTaskTemplate> CopyAsync(TaskTemplate template, Project project, CancellationToken cancellationToken);

    /// <summary>As <see cref="CopyAsync(TaskTemplate, Project, CancellationToken)" /> for several <paramref name="templates" /> of one project or project template at once; answers a copy for each, in their order.</summary>
    Task<IReadOnlyList<SavedTaskTemplate>> CopyAsync(IReadOnlyList<TaskTemplate> templates, Project project, CancellationToken cancellationToken);

    /// <summary>As <see cref="CopyAsync(IReadOnlyList{TaskTemplate}, Project, CancellationToken)" />, into <paramref name="target" />, loaded with its setup.</summary>
    Task<IReadOnlyList<SavedTaskTemplate>> CopyAsync(IReadOnlyList<TaskTemplate> templates, ProjectTemplate target, CancellationToken cancellationToken);
}
