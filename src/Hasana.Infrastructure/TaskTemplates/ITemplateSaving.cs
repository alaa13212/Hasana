using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Saves the tasks a Task template holds, with their parts.</summary>
internal interface ITemplateSaving
{
    /// <summary>
    ///     Makes the tasks of <paramref name="template" />, whose project is loaded and held by the open change, those of <paramref name="form" />; refuses as
    ///     <see cref="ITaskTemplateService.ChangeTemplateAsync" /> says.
    /// </summary>
    Task SaveAsync(TaskTemplate template, TaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>Forgets the stored files of the template with <paramref name="templateId" />, which the open change deletes, unless something else holds them.</summary>
    Task ReleaseFilesAsync(long templateId, CancellationToken cancellationToken);
}
