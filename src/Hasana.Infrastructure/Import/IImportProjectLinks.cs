namespace Hasana.Infrastructure.Import;

/// <summary>Turns the links to Asana projects in the verdicts, projects, goals, Task templates and Status updates a load brought in into Mentions; <see cref="IImportLinks" /> does so in the descriptions and comments of its tasks.</summary>
internal interface IImportProjectLinks
{
    /// <summary>
    ///     Writes each link to an Asana project that Hasana holds, in the verdicts, the descriptions of projects, goals and Task templates and the Status updates the load with the id <paramref name="loadId" /> brought in and
    ///     nobody changed since, as a Mention of that project; throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task LinkAsync(long loadId, CancellationToken cancellationToken);
}
