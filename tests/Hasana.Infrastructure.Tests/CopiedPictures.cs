using SkiaSharp;

namespace Hasana.Infrastructure.Tests;

/// <summary>Pictures that tests have copies made of, and what the copies show.</summary>
internal static class CopiedPictures
{
    private const int EXIF_ORIENTATION_OFFSET = 28;

    /// <summary>A picture whose first half across is red and whose other half is blue.</summary>
    public static byte[] Picture(SKSizeI size, SKEncodedImageFormat kind)
    {
        using SKBitmap picture = new(new SKImageInfo(size.Width, size.Height));
        using (SKCanvas canvas = new(picture))
        {
            canvas.Clear(SKColors.Blue);
            using SKPaint red = new();
            red.Color = SKColors.Red;
            canvas.DrawRect(0, 0, size.Width / 2f, size.Height, red);
        }

        using SKData file = picture.Encode(kind, 100);
        return file.ToArray();
    }

    /// <summary>The <paramref name="photo" /> with an EXIF part that says how it was stored.</summary>
    public static byte[] Oriented(byte[] photo, byte orientation)
    {
        byte[] exif = Convert.FromHexString("FFE100224578696600004D4D002A000000080001011200030000000100010000" + "00000000");
        exif[EXIF_ORIENTATION_OFFSET + 1] = orientation;
        return [.. photo[..2], .. exif, .. photo[2..]];
    }

    /// <summary>The picture in <paramref name="copy" />, which has to be a WebP.</summary>
    public static SKBitmap Read(byte[]? copy)
    {
        Assert.NotNull(copy);
        using SKCodec codec = SKCodec.Create(new MemoryStream(copy));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        return SKBitmap.Decode(copy);
    }

    /// <summary>Fails when the colours differ by more than a lossy copy may.</summary>
    public static void AssertColour(SKColor expected, SKColor actual)
    {
        Assert.InRange(actual.Red - expected.Red, -30, 30);
        Assert.InRange(actual.Green - expected.Green, -30, 30);
        Assert.InRange(actual.Blue - expected.Blue, -30, 30);
    }
}
