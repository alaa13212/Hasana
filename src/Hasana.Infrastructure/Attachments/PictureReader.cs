using SkiaSharp;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Reads pictures, which may be broken, huge or hostile.</summary>
internal static class PictureReader
{
    /// <summary>How many times larger than asked for a picture is read at when its kind can be read smaller than it is.</summary>
    private const int READ_SCALE = 4;

    public static readonly SKSamplingOptions SAMPLING = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>How long the work on one picture may take.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>What the files of each kind that is read hold, and where.</summary>
    private static readonly (int Offset, byte[] Bytes)[] SIGNATURES =
    [
        (0, [0x89, (byte)'P', (byte)'N', (byte)'G']),
        (0, [0xFF, 0xD8, 0xFF]),
        (0, "GIF8"u8.ToArray()),
        (0, "BM"u8.ToArray()),
        (8, "WEBP"u8.ToArray()),
    ];

    /// <summary>
    ///     What <paramref name="make" /> makes of a picture within the time limit; null when it fails or makes nothing, after telling <paramref name="onNothing" /> the failure, if
    ///     any, and whether the time was up.
    /// </summary>
    public static T? TryInTime<T>(Func<CancellationToken, T?> make, Action<Exception?, bool> onNothing, CancellationToken cancellationToken)
        where T : class
    {
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(WORK_LIMIT);
        T? made = null;
        Exception? failure = null;
        try
        {
            made = make(time.Token);
        }
        catch (Exception thrown)
        {
            failure = thrown;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (made is null)
            onNothing(failure, time.IsCancellationRequested);

        return made;
    }

    /// <summary>
    ///     The first frame of <paramref name="picture" /> as it is meant to be seen, no larger than <paramref name="scaleOf" /> says of its size; null when it is broken, of a kind
    ///     that cannot be read, too large for <paramref name="scaleOf" /> to give a scale or not read before <paramref name="cancellationToken" /> ends.
    /// </summary>
    public static SKBitmap? TryRead(byte[] picture, Func<SKSizeI, double?> scaleOf, CancellationToken cancellationToken)
    {
        if (!SIGNATURES.Any(signature => picture.AsSpan(Math.Min(signature.Offset, picture.Length)).StartsWith(signature.Bytes)))
            return null;

        using StoppableStream content = new(picture, cancellationToken);
        using SKCodec? codec = SKCodec.Create(content);
        if (codec is null || scaleOf(codec.Info.Size) is not { } asked)
            return null;

        double scale = Math.Min(1, asked);
        using SKBitmap? read = Read(codec, (float)Math.Min(1, scale * READ_SCALE));
        if (read is null || cancellationToken.IsCancellationRequested)
            return null;

        SKSizeI size = new(Math.Max(1, (int)Math.Round(codec.Info.Width * scale)), Math.Max(1, (int)Math.Round(codec.Info.Height * scale)));
        using SKBitmap? sized = read.Resize(read.Info.WithSize(size), SAMPLING);
        return sized is null ? null : Turned(sized, codec.EncodedOrigin);
    }

    /// <summary>The first frame of the picture, smaller by <paramref name="scale" /> when its kind allows; null when it cannot be read whole.</summary>
    private static SKBitmap? Read(SKCodec codec, float scale)
    {
        SKSizeI size = codec.GetScaledDimensions(scale);
        SKBitmap read = new(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(read.Info, read.GetPixels()) == SKCodecResult.Success)
            return read;

        read.Dispose();
        return null;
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
