using SkiaSharp;

namespace Hasana.Server.Apis.Tests;

/// <summary>Pictures that tests attach.</summary>
internal static class TestPictures
{
    /// <summary>The start of a PNG that says it is 60,000 pixels on each side.</summary>
    public static readonly byte[] HUGE = Convert.FromHexString("89504E470D0A1A0A0000000D494844520000EA600000EA6008020000008E6A3F5C");

    /// <summary>A PNG of <paramref name="width" /> by <paramref name="height" /> pixels.</summary>
    public static byte[] Png(int width, int height)
    {
        using SKBitmap picture = new(new SKImageInfo(width, height));
        picture.Erase(SKColors.Red);
        using SKData file = picture.Encode(SKEncodedImageFormat.Png, 100);
        return file.ToArray();
    }
}
