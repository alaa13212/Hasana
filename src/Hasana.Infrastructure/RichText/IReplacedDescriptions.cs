namespace Hasana.Infrastructure.RichText;

/// <summary>Tells people when a save replaced words they had saved in a description.</summary>
internal interface IReplacedDescriptions
{
    /// <summary>
    ///     Tells everybody else whose words <paramref name="replacement" /> dropped, saved after the writing its writer started from; for an Agent, whoever saved the description last,
    ///     unless every word of it still stands. Each is told once for each editor, and only one who may still read the item. The caller holds the item and saves.
    /// </summary>
    Task TellAsync(DescriptionReplacement replacement, CancellationToken cancellationToken);
}
