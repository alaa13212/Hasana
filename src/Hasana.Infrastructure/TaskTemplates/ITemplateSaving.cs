using Hasana.Application.TaskTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Saves the tasks a Task template holds, with their parts.</summary>
internal interface ITemplateSaving
{
    /// <summary>What <paramref name="form" /> says, ready to save.</summary>
    WrittenTemplate Read(TaskTemplateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes the tasks of <paramref name="template" />, whose project, or project template with its setup, is loaded and held by the open change, those of <paramref name="written" />; refuses as
    ///     <see cref="ITaskTemplateService.ChangeTemplateAsync" /> says.
    /// </summary>
    Task SaveAsync(TaskTemplate template, WrittenTemplate written, CancellationToken cancellationToken);

    /// <summary>Forgets the stored files of the templates with <paramref name="templateIds" />, which the open change deletes, unless something else holds them.</summary>
    Task ReleaseFilesAsync(IReadOnlyCollection<long> templateIds, CancellationToken cancellationToken);
}
