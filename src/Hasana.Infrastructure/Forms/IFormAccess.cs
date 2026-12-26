using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Forms;

/// <summary>Reads who may change Forms.</summary>
internal interface IFormAccess
{
    /// <summary>The id of the project of the Form with <paramref name="formId" />; refuses with <see cref="Refusal.UnknownForm" /> when there is none.</summary>
    Task<long> FindProjectIdAsync(long formId, CancellationToken cancellationToken);

    /// <summary>The project of a Form; refuses with <see cref="Refusal.UnknownForm" /> unless the caller may read it.</summary>
    Task<Project> ReadProjectAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change the Forms of <paramref name="project" />, which no agent may.</summary>
    Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.FormChangeNotAllowed" /> unless the caller may change the Forms of <paramref name="project" />.</summary>
    Task RequireChangeAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Refuses unless the caller may change the Form with <paramref name="formId" />.</summary>
    Task RequireChangeAsync(long formId, CancellationToken cancellationToken);
}
