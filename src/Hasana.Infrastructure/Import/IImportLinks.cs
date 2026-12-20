namespace Hasana.Infrastructure.Import;

/// <summary>Turns the links to Asana tasks in what a load brought in into Mentions, relating the tasks they name.</summary>
internal interface IImportLinks
{
    /// <summary>
    ///     Writes each link to an Asana task that Hasana holds, in the descriptions and comments of the tasks the load with the id <paramref name="loadId" /> added, as a Mention of that
    ///     task, and relates the two tasks when they may be related, recording nothing in their activity; throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task LinkAsync(long loadId, CancellationToken cancellationToken);
}
