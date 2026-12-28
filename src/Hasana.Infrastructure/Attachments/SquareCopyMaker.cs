using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

internal sealed class SquareCopyMaker : ISquareCopyMaker
{
    private const int QUALITY = 85;

    public IReadOnlyList<byte[]>? TryMake(byte[] picture, IReadOnlyList<int> sides, CancellationToken cancellationToken)
    {
        using SKBitmap? read = PictureReader.TryRead(picture, size => (double)sides.Max() / Math.Min(size.Width, size.Height), cancellationToken);
        return read is null ? null : sides.Select(side => Square(read, side)).ToList();
    }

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
