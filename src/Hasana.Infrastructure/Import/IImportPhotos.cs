namespace Hasana.Infrastructure.Import;

/// <summary>Gives the people from Asana the photos of the Raw crawl.</summary>
internal interface IImportPhotos
{
    /// <summary>Queues a <see cref="KeepAsanaPhoto" /> for each user with a photo in the Raw crawl who is a person or may be one by the time it runs, inside the transaction that holds the import.</summary>
    Task BringInAsync(CancellationToken cancellationToken);
}
