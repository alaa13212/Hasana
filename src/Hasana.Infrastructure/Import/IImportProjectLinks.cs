namespace Hasana.Infrastructure.Import;

/// <summary>Turns the links to Asana projects in what a load brought in into Mentions.</summary>
internal interface IImportProjectLinks
{
    /// <summary>
    ///     Writes each link to an Asana project that Hasana holds, in the descriptions, comments and verdicts of the tasks, the descriptions of the goals and the Status updates the load with the id
    ///     <paramref name="loadId" /> added, as a Mention of that project; throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task LinkAsync(long loadId, CancellationToken cancellationToken);
}
