using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

internal sealed class SmallCopyMaker : ISmallCopyMaker
{
    /// <summary>The longer side of a small copy, in pixels.</summary>
    public const int SIDE = 256;

    /// <summary>The most pixels a picture may have.</summary>
    private const long MAX_PIXELS = 64_000_000;

    /// <summary>The longer side a picture is read at when its kind can be read smaller than it is.</summary>
    private const int READ_SIDE = SIDE * 4;

    private const int QUALITY = 80;

    private static readonly SKSamplingOptions SAMPLING = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>What the files of each kind that is read hold, and where.</summary>
    private static readonly (int Offset, byte[] Bytes)[] SIGNATURES =
    [
        (0, [0x89, (byte)'P', (byte)'N', (byte)'G']),
        (0, [0xFF, 0xD8, 0xFF]),
        (0, "GIF8"u8.ToArray()),
        (0, "BM"u8.ToArray()),
        (8, "WEBP"u8.ToArray()),
    ];

    public byte[]? TryMake(byte[] picture, CancellationToken cancellationToken)
    {
        if (!SIGNATURES.Any(signature => picture.AsSpan(Math.Min(signature.Offset, picture.Length)).StartsWith(signature.Bytes)))
            return null;

        using StoppableStream content = new(picture, cancellationToken);
        using SKCodec? codec = SKCodec.Create(content);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MAX_PIXELS)
            return null;

        using SKBitmap? read = Read(codec);
        if (read is null || cancellationToken.IsCancellationRequested)
            return null;

        using SKBitmap? small = read.Resize(read.Info.WithSize(Within(read.Info.Size, SIDE)), SAMPLING);
        if (small is null)
            return null;

        using SKBitmap upright = Turned(small, codec.EncodedOrigin);
        using SKData? copy = upright.Encode(SKEncodedImageFormat.Webp, QUALITY);
        return copy?.ToArray();
    }

    /// <summary>The first frame of the picture, smaller when its kind allows; null when it cannot be read whole.</summary>
    private static SKBitmap? Read(SKCodec codec)
    {
        float scale = Math.Min(1f, (float)READ_SIDE / Math.Max(codec.Info.Width, codec.Info.Height));
        SKSizeI size = codec.GetScaledDimensions(scale);
        SKBitmap read = new(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(read.Info, read.GetPixels()) == SKCodecResult.Success)
            return read;

        read.Dispose();
        return null;
    }

    /// <summary>The size of the same shape as <paramref name="size" /> whose longer side is at most <paramref name="side" />.</summary>
    private static SKSizeI Within(SKSizeI size, int side)
    {
        double scale = Math.Min(1, (double)side / Math.Max(size.Width, size.Height));
        return new SKSizeI(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));
    }

    /// <summary>A copy of <paramref name="picture" /> as it is meant to be seen, when it was stored turned or mirrored as <paramref name="origin" /> says.</summary>
    private static SKBitmap Turned(SKBitmap picture, SKEncodedOrigin origin)
    {
        int width = picture.Width;
        int height = picture.Height;
        SKMatrix turn = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        bool isOnItsSide = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        SKBitmap turned = new(isOnItsSide ? picture.Info.WithSize(height, width) : picture.Info);
        using SKCanvas canvas = new(turned);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(turn);
        canvas.DrawBitmap(picture, 0, 0, SAMPLING);
        return turned;
    }
}
