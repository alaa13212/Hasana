namespace Hasana.Infrastructure.Projects;

/// <summary>Writes the history of a Project description.</summary>
internal interface IProjectDescriptionHistory
{
    /// <summary>
    ///     Adds the change to the project's activity, saved with the next save: folded into the person's latest entry when they made it
    ///     in the same mode within five minutes of that entry's first save, which an edit back to the entry's start removes.
    /// </summary>
    Task RecordAsync(ProjectDescriptionEdit edit, CancellationToken cancellationToken);
}
