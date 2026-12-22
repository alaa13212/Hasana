namespace Hasana.Infrastructure.Import;

/// <summary>Brings the status updates of a crawled project into Hasana.</summary>
internal interface IImportStatusUpdates
{
    /// <summary>
    ///     Adds the status updates among <paramref name="facts" /> to the saved Delivery project of <paramref name="structure" />, with Asana's authors and posting times and the entries of the Import
    ///     report about them; a Backlog takes none. Tells nobody and leaves the project's completion alone.
    /// </summary>
    Task AddAsync(ProjectFacts facts, ProjectStructure structure, CancellationToken cancellationToken);
}
