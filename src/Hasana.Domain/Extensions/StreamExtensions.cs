namespace Hasana.Domain.Extensions;

/// <summary>Helpers for streams.</summary>
public static class StreamExtensions
{
    /// <summary>Everything <paramref name="content" /> holds, or null when that is more than <paramref name="maxBytes" /> bytes.</summary>
    public static async Task<byte[]?> ReadWithinAsync(this Stream content, int maxBytes, CancellationToken cancellationToken) =>
        (await content.ReadInPlaceWithinAsync(maxBytes, cancellationToken))?.ToArray();

    /// <summary>
    ///     Everything <paramref name="content" /> holds, in the one buffer of <paramref name="maxBytes" /> bytes and one more it was read
    ///     into, or null when that is more than <paramref name="maxBytes" /> bytes.
    /// </summary>
    public static async Task<ReadOnlyMemory<byte>?> ReadInPlaceWithinAsync(this Stream content, int maxBytes, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[maxBytes + 1];
        int length = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        if (length > maxBytes)
            return null;

        return buffer.AsMemory(0, length);
    }
}
