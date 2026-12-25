using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Carries the Forms, Rules and Task templates of projects into project templates and back. The open change holds both sides, and nothing is recorded in the Project activity.</summary>
internal interface ITemplateParts
{
    /// <summary>Gives the template, saved with its sections, Custom fields and Tags, copies of those of the project, and answers what everything is called there, the Forms too.</summary>
    Task<SetupIds> KeepAsync(SetupCarry carry, CancellationToken cancellationToken);

    /// <summary>Gives the project, saved with its sections, Custom fields and Tags, those of the template, read with its setup: Forms closed under new links, and Rules on as they are in the template.</summary>
    Task<MadeParts> MakeAsync(SetupCarry carry, CancellationToken cancellationToken);

    /// <summary>Has the choices of the Forms of the template with <paramref name="templateId" /> that are linked to a Dropdown among <paramref name="fields" /> offer its options as they are now, as a new version of each Form that changes.</summary>
    Task FollowFieldsAsync(long templateId, IReadOnlyList<CustomFieldSummary> fields, CancellationToken cancellationToken);
}
