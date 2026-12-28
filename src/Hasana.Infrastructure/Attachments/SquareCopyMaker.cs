using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

internal sealed class SquareCopyMaker : ISquareCopyMaker
{
    /// <summary>The side of a large copy, in pixels.</summary>
    private const int LARGE_SIDE = 256;

    /// <summary>The side of a small copy, in pixels.</summary>
    private const int SMALL_SIDE = 96;

    /// <summary>The longest side a picture may have, in pixels.</summary>
    private const int MAX_SIDE = 4096;

    private const int QUALITY = 85;

    public SquareCopies? TryMake(byte[] picture, CancellationToken cancellationToken)
    {
        using SKBitmap? read = PictureReader.TryRead(picture, ScaleOf, cancellationToken);
        return read is null ? null : new SquareCopies(Square(read, LARGE_SIDE), Square(read, SMALL_SIDE));
    }

    private static double? ScaleOf(SKSizeI size) => Math.Max(size.Width, size.Height) > MAX_SIDE ? null : (double)LARGE_SIDE / Math.Min(size.Width, size.Height);

    /// <summary>The middle square of <paramref name="picture" /> at most <paramref name="side" /> pixels wide, on white where the picture is see-through.</summary>
    private static byte[] Square(SKBitmap picture, int side)
    {
        int whole = Math.Min(picture.Width, picture.Height);
        SKRect middle = SKRect.Create((picture.Width - whole) / 2, (picture.Height - whole) / 2, whole, whole);
        int size = Math.Min(side, whole);
        using SKBitmap square = new(picture.Info.WithSize(size, size));
        using SKCanvas canvas = new(square);
        canvas.Clear(SKColors.White);
        using SKImage image = SKImage.FromBitmap(picture);
        canvas.DrawImage(image, middle, SKRect.Create(size, size), PictureReader.SAMPLING);
        canvas.Flush();
        using SKData copy = square.Encode(SKEncodedImageFormat.Webp, QUALITY);
        return copy.ToArray();
    }
}
