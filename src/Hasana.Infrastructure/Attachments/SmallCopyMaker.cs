using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

internal sealed class SmallCopyMaker : ISmallCopyMaker
{
    /// <summary>The longer side of a small copy, in pixels.</summary>
    public const int SIDE = 256;

    private const int QUALITY = 80;

    public byte[]? TryMake(byte[] picture, CancellationToken cancellationToken)
    {
        using SKBitmap? small = PictureReader.TryRead(picture, size => (double)SIDE / Math.Max(size.Width, size.Height), cancellationToken);
        using SKData? copy = small?.Encode(SKEncodedImageFormat.Webp, QUALITY);
        return copy?.ToArray();
    }
}
