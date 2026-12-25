namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Carries the Forms, Rules and Task templates of projects into project templates and back. The open change holds both sides, and nothing is recorded in the Project activity.</summary>
internal interface ITemplateParts
{
    /// <summary>Gives the template, saved with its sections, Custom fields and Tags, copies of those of the project.</summary>
    Task KeepAsync(SetupCarry carry, CancellationToken cancellationToken);

    /// <summary>Gives the project, saved with its sections, Custom fields and Tags, those of the template, read with its setup: Forms closed under new links, and Rules on as they are in the template.</summary>
    Task<MadeParts> MakeAsync(SetupCarry carry, CancellationToken cancellationToken);
}
