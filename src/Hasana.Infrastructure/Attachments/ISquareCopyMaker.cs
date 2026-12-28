namespace Hasana.Infrastructure.Attachments;

/// <summary>Makes square copies of pictures, which may be broken, huge or hostile.</summary>
internal interface ISquareCopyMaker
{
    /// <summary>
    ///     A WebP copy of the middle square of <paramref name="picture" /> for each of <paramref name="sides" />, in pixels, none enlarged and with nothing else that the file holds;
    ///     null when it is broken, of a kind that cannot be read, over the pixel limit or not read before <paramref name="cancellationToken" /> ends.
    /// </summary>
    IReadOnlyList<byte[]>? TryMake(byte[] picture, IReadOnlyList<int> sides, CancellationToken cancellationToken);
}
