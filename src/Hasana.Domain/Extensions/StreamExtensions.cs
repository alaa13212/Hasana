namespace Hasana.Domain.Extensions;

/// <summary>Helpers for streams.</summary>
public static class StreamExtensions
{
    /// <summary>Everything <paramref name="content" /> holds, or null when that is more than <paramref name="maxBytes" /> bytes.</summary>
    public static async Task<byte[]?> ReadWithinAsync(this Stream content, int maxBytes, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[maxBytes + 1];
        int length = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return length > maxBytes ? null : buffer[..length];
    }
}
