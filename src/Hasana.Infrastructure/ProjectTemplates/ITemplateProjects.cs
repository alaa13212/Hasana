using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Makes projects from project templates.</summary>
internal interface ITemplateProjects
{
    /// <summary>Makes the project <paramref name="form" /> asks for from the template it names; refuses with <see cref="Refusal.UnknownProjectTemplate" /> and as <see cref="IProjectTemplateService.CreateProjectAsync" /> says.</summary>
    Task<ProjectFromTemplate> CreateAsync(ProjectFromTemplateForm form, CancellationToken cancellationToken);
}
