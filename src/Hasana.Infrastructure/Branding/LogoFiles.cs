using System.Buffers.Binary;
using Hasana.Application.Branding;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Attachments;

namespace Hasana.Infrastructure.Branding;

/// <summary>Tells what kind of picture an uploaded logo file is.</summary>
internal static class LogoFiles
{
    public const string PNG = "image/png";

    public const string SVG = "image/svg+xml";

    private const ulong PNG_SIGNATURE = 0x89504E470D0A1A0A;

    /// <summary>The fewest bytes of a PNG: its signature and whole header chunk.</summary>
    private const int PNG_MIN_LENGTH = 33;

    private const int PNG_HEADER_LENGTH_AT = 8;
    private const int PNG_HEADER_TYPE_AT = 12;
    private const int PNG_WIDTH_AT = 16;
    private const int PNG_HEIGHT_AT = 20;
    private const uint PNG_HEADER_LENGTH = 13;

    /// <summary>The chunk type <c>IHDR</c>.</summary>
    private const uint PNG_HEADER_TYPE = 0x49484452;

    private const uint PNG_MAX_SIDE = 16_384;

    /// <summary>The content type of <paramref name="content" />; refuses a file that is neither a PNG nor an SVG picture.</summary>
    public static string ContentTypeOf(byte[] content)
    {
        if (IsPng(content))
            return PNG;

        return SvgReader.IsSvg(content) ? SVG : throw new RefusedException(Refusal.InvalidLogo);
    }

    /// <summary>Refuses a picture made from a logo that is too large or no PNG.</summary>
    public static void RequirePng(byte[] content)
    {
        if (content.Length > LogoUpload.SIZE_LIMIT || !IsPng(content))
            throw new RefusedException(Refusal.InvalidLogo);
    }

    private static bool IsPng(byte[] content) =>
        content.Length >= PNG_MIN_LENGTH && BinaryPrimitives.ReadUInt64BigEndian(content) == PNG_SIGNATURE &&
        NumberAt(content, PNG_HEADER_LENGTH_AT) == PNG_HEADER_LENGTH && NumberAt(content, PNG_HEADER_TYPE_AT) == PNG_HEADER_TYPE &&
        NumberAt(content, PNG_WIDTH_AT) is > 0 and <= PNG_MAX_SIDE && NumberAt(content, PNG_HEIGHT_AT) is > 0 and <= PNG_MAX_SIDE;

    private static uint NumberAt(byte[] content, int offset) => BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(offset));
}
