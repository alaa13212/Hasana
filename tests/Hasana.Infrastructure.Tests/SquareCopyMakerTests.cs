using Hasana.Infrastructure.Attachments;
using SkiaSharp;

namespace Hasana.Infrastructure.Tests;

public sealed class SquareCopyMakerTests
{
    private static readonly SquareCopyMaker MAKER = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The photo is red at its start and blue at its end as stored.</summary>
    [Theory]
    [InlineData(1, 10, 128)]
    [InlineData(3, 245, 128)]
    [InlineData(6, 128, 10)]
    [InlineData(8, 128, 245)]
    public void A_photo_stored_turned_stands_upright_in_both_copies(byte orientation, int redX, int redY)
    {
        byte[] photo = CopiedPictures.Oriented(CopiedPictures.Picture(new SKSizeI(1200, 600), SKEncodedImageFormat.Jpeg), orientation);

        SquareCopies? copies = MAKER.TryMake(photo, Ct);

        Assert.NotNull(copies);
        using SKBitmap large = CopiedPictures.Read(copies.Large);
        using SKBitmap small = CopiedPictures.Read(copies.Small);
        Assert.Equal((256, 256, 96, 96), (large.Width, large.Height, small.Width, small.Height));
        CopiedPictures.AssertColour(SKColors.Red, large.GetPixel(redX, redY));
        CopiedPictures.AssertColour(SKColors.Blue, large.GetPixel(255 - redX, 255 - redY));
        CopiedPictures.AssertColour(SKColors.Red, small.GetPixel(redX * 96 / 256, redY * 96 / 256));
    }

    [Theory]
    [InlineData(4096, 300, true)]
    [InlineData(4097, 300, false)]
    [InlineData(300, 4097, false)]
    public void A_picture_longer_than_the_limit_on_a_side_is_not_read(int width, int height, bool isRead) =>
        Assert.Equal(isRead, MAKER.TryMake(CopiedPictures.Picture(new SKSizeI(width, height), SKEncodedImageFormat.Png), Ct) is not null);
}
