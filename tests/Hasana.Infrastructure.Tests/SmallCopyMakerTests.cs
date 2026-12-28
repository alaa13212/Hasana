using System.Buffers.Binary;
using Hasana.Infrastructure.Attachments;
using SkiaSharp;

namespace Hasana.Infrastructure.Tests;

public sealed class SmallCopyMakerTests
{
    /// <summary>A GIF of one red pixel.</summary>
    private static readonly byte[] GIF = Convert.FromHexString("47494638396101000100800000FF000000000021F90400000000002C00000000010001000002024401003B");

    private static readonly SmallCopyMaker MAKER = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void A_picture_gets_a_small_WebP_of_its_shape(SKEncodedImageFormat kind)
    {
        using SKBitmap copy = CopiedPictures.Read(MAKER.TryMake(CopiedPictures.Picture(new SKSizeI(2000, 1000), kind), Ct));

        Assert.Equal((SmallCopyMaker.SIDE, SmallCopyMaker.SIDE / 2), (copy.Width, copy.Height));
        CopiedPictures.AssertColour(SKColors.Red, copy.GetPixel(10, 60));
        CopiedPictures.AssertColour(SKColors.Blue, copy.GetPixel(245, 60));
    }

    [Fact]
    public void A_GIF_and_a_BMP_get_one_and_a_small_picture_is_not_enlarged()
    {
        using SKBitmap gif = CopiedPictures.Read(MAKER.TryMake(GIF, Ct));
        using SKBitmap bmp = CopiedPictures.Read(MAKER.TryMake(Bmp(), Ct));

        Assert.Equal((1, 1), (gif.Width, gif.Height));
        CopiedPictures.AssertColour(SKColors.Red, gif.GetPixel(0, 0));
        Assert.Equal((4, 4), (bmp.Width, bmp.Height));
    }

    [Fact]
    public void A_very_long_picture_keeps_at_least_a_pixel_of_its_width()
    {
        using SKBitmap copy = CopiedPictures.Read(MAKER.TryMake(CopiedPictures.Picture(new SKSizeI(4000, 2), SKEncodedImageFormat.Png), Ct));

        Assert.Equal((SmallCopyMaker.SIDE, 1), (copy.Width, copy.Height));
    }

    [Fact]
    public void What_a_picture_shows_through_stays_see_through()
    {
        using SKBitmap clear = new(new SKImageInfo(300, 300, SKColorType.Rgba8888, SKAlphaType.Premul));
        clear.Erase(SKColors.Transparent);
        using SKData file = clear.Encode(SKEncodedImageFormat.Png, 100);

        using SKBitmap copy = CopiedPictures.Read(MAKER.TryMake(file.ToArray(), Ct));

        Assert.Equal(0, copy.GetPixel(100, 100).Alpha);
    }

    /// <summary>The picture is red at its start and blue at its end as stored.</summary>
    [Theory]
    [InlineData(1, false, 10, 60)]
    [InlineData(2, false, 245, 60)]
    [InlineData(3, false, 245, 60)]
    [InlineData(4, false, 10, 60)]
    [InlineData(5, true, 60, 10)]
    [InlineData(6, true, 60, 10)]
    [InlineData(7, true, 60, 245)]
    [InlineData(8, true, 60, 245)]
    public void A_photo_stored_turned_stands_upright(byte orientation, bool isOnItsSide, int redX, int redY)
    {
        byte[] photo = CopiedPictures.Oriented(CopiedPictures.Picture(new SKSizeI(1200, 600), SKEncodedImageFormat.Jpeg), orientation);

        using SKBitmap copy = CopiedPictures.Read(MAKER.TryMake(photo, Ct));

        Assert.Equal(isOnItsSide ? (128, 256) : (256, 128), (copy.Width, copy.Height));
        CopiedPictures.AssertColour(SKColors.Red, copy.GetPixel(redX, redY));
    }

    [Fact]
    public void A_broken_picture_and_a_file_of_another_kind_get_none()
    {
        byte[] whole = CopiedPictures.Picture(new SKSizeI(2000, 1000), SKEncodedImageFormat.Png);

        Assert.Null(MAKER.TryMake(whole[..(whole.Length / 2)], Ct));
        Assert.Null(MAKER.TryMake([1, 2, 3], Ct));
        Assert.Null(MAKER.TryMake([], Ct));
        Assert.Null(MAKER.TryMake("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray(), Ct));
        Assert.Null(MAKER.TryMake("\0\0\0\u0020ftypavif\0\0\0\0avifmif1"u8.ToArray(), Ct));
    }

    [Fact]
    public void A_picture_of_too_many_pixels_is_not_read()
    {
        byte[] huge = Bmp();
        BinaryPrimitives.WriteInt32LittleEndian(huge.AsSpan(18), 8001);
        BinaryPrimitives.WriteInt32LittleEndian(huge.AsSpan(22), 8000);

        Assert.Null(MAKER.TryMake(huge, Ct));
    }

    [Fact]
    public void Reading_stops_once_the_time_is_up()
    {
        using CancellationTokenSource time = new();
        time.Cancel();

        Assert.Null(MAKER.TryMake(CopiedPictures.Picture(new SKSizeI(2000, 1000), SKEncodedImageFormat.Png), time.Token));
    }

    /// <summary>A black BMP of four by four pixels.</summary>
    private static byte[] Bmp()
    {
        byte[] file = new byte[102];
        "BM"u8.CopyTo(file);
        (file[2], file[10], file[14], file[18], file[22], file[26], file[28]) = (102, 54, 40, 4, 4, 1, 24);
        return file;
    }
}
