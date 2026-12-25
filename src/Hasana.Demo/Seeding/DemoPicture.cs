using SkiaSharp;

namespace Hasana.Demo.Seeding;

/// <summary>Draws the pictures attached to the demo's tasks.</summary>
internal static class DemoPicture
{
    private const int WIDTH = 1200;
    private const int HEIGHT = 750;
    private const int SHAPES = 14;
    private const int DEGREES = 360;
    private const int QUALITY = 90;

    /// <summary>A PNG picture of shapes in colours of its own, which follow from <paramref name="words" />.</summary>
    public static MemoryStream Draw(string words)
    {
        Random random = new(words.Aggregate(17, (seed, letter) => unchecked(seed * 31 + letter)));
        int hue = random.Next(DEGREES);
        using SKSurface surface = SKSurface.Create(new SKImageInfo(WIDTH, HEIGHT));
        using SKPaint paint = new();
        paint.IsAntialias = true;
        surface.Canvas.Clear(SKColor.FromHsl(hue, 45, 22));
        for (int shape = 0; shape < SHAPES; shape++)
        {
            paint.Color = SKColor.FromHsl((hue + random.Next(80)) % DEGREES, 60, random.Next(35, 75), (byte)random.Next(90, 200));
            float size = random.Next(60, 260);
            if (shape % 2 == 0)
                surface.Canvas.DrawCircle(random.Next(WIDTH), random.Next(HEIGHT), size, paint);
            else
                surface.Canvas.DrawRoundRect(random.Next(WIDTH), random.Next(HEIGHT), size * 1.6f, size, 28, 28, paint);
        }

        MemoryStream picture = new();
        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, QUALITY);
        data.SaveTo(picture);
        picture.Position = 0;
        return picture;
    }
}
