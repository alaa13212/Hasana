using SkiaSharp;

namespace Hasana.Server.Apis.Tests;

/// <summary>Pictures that tests attach.</summary>
internal static class TestPictures
{
    /// <summary>The start of a PNG that says it is 60,000 pixels on each side.</summary>
    public static readonly byte[] HUGE = Convert.FromHexString("89504E470D0A1A0A0000000D494844520000EA600000EA6008020000008E6A3F5C");

    /// <summary>A whole black BMP of four by four pixels, all of whose bytes are ASCII.</summary>
    public static string AsciiBmp { get; } = "BM\u0066\0\0\0\0\0\0\0\u0036\0\0\0\u0028\0\0\0\u0004\0\0\0\u0004\0\0\0\u0001\0\u0018" + new string('\0', 73);

    /// <summary>A PNG of <paramref name="width" /> by <paramref name="height" /> pixels.</summary>
    public static byte[] Png(int width, int height)
    {
        using SKBitmap picture = new(new SKImageInfo(width, height));
        picture.Erase(SKColors.Red);
        using SKData file = picture.Encode(SKEncodedImageFormat.Png, 100);
        return file.ToArray();
    }
}
