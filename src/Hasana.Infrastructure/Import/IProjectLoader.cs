namespace Hasana.Infrastructure.Import;

/// <summary>Brings one crawled project into Hasana with everything the crawl holds of it.</summary>
internal interface IProjectLoader
{
    /// <summary>
    ///     Adds a project for the crawled project with its sections, custom fields, tasks, subtasks, tags, comments, attachments and likes, in batches, each stamped with the load; throws
    ///     <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task LoadAsync(ProjectLoad load, CancellationToken cancellationToken);
}
