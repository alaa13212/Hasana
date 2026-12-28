using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

internal sealed class SmallCopyMaker : ISmallCopyMaker
{
    /// <summary>The longer side of a small copy, in pixels.</summary>
    public const int SIDE = 256;

    /// <summary>The most pixels a picture may have.</summary>
    private const long MAX_PIXELS = 64_000_000;

    private const int QUALITY = 80;

    public byte[]? TryMake(byte[] picture, CancellationToken cancellationToken)
    {
        using SKBitmap? small = PictureReader.TryRead(picture, ScaleOf, cancellationToken);
        using SKData? copy = small?.Encode(SKEncodedImageFormat.Webp, QUALITY);
        return copy?.ToArray();
    }

    private static double? ScaleOf(SKSizeI size) => (long)size.Width * size.Height > MAX_PIXELS ? null : (double)SIDE / Math.Max(size.Width, size.Height);
}
