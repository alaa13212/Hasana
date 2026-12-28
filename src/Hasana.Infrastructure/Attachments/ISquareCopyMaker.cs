namespace Hasana.Infrastructure.Attachments;

/// <summary>Makes square copies of pictures, which may be broken, huge or hostile.</summary>
internal interface ISquareCopyMaker
{
    /// <summary>
    ///     WebP copies of the middle square of <paramref name="picture" />, none enlarged and with nothing else that the file holds; null when it is broken, of a kind that cannot be
    ///     read, too long on a side or not read before <paramref name="cancellationToken" /> ends.
    /// </summary>
    SquareCopies? TryMake(byte[] picture, CancellationToken cancellationToken);
}
