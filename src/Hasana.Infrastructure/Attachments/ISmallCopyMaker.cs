namespace Hasana.Infrastructure.Attachments;

/// <summary>Makes small copies of pictures, which may be broken, huge or hostile.</summary>
internal interface ISmallCopyMaker
{
    /// <summary>
    ///     A small WebP copy of <paramref name="picture" />; null when it is broken, of a kind that cannot be read, over the pixel limit or
    ///     not read before <paramref name="cancellationToken" /> ends.
    /// </summary>
    byte[]? TryMake(byte[] picture, CancellationToken cancellationToken);
}
