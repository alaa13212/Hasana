using System.Buffers.Binary;
using System.Xml;
using Hasana.Application.Branding;
using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Branding;

/// <summary>Tells what kind of picture an uploaded logo file is.</summary>
internal static class LogoFiles
{
    public const string PNG = "image/png";

    public const string SVG = "image/svg+xml";

    private const string SVG_NAMESPACE = "http://www.w3.org/2000/svg";
    private const string SVG_ROOT = "svg";
    private const ulong PNG_SIGNATURE = 0x89504E470D0A1A0A;

    /// <summary>The fewest bytes of a PNG: its signature and header.</summary>
    private const int PNG_MIN_LENGTH = 24;

    /// <summary>The content type of <paramref name="content" />; refuses a file that is too large or neither a PNG nor an SVG picture.</summary>
    public static string ContentTypeOf(byte[] content)
    {
        if (content.Length > LogoUpload.SIZE_LIMIT)
            throw new RefusedException(Refusal.LogoTooLarge);
        if (IsPng(content))
            return PNG;

        return IsSvg(content) ? SVG : throw new RefusedException(Refusal.InvalidLogo);
    }

    /// <summary>Refuses a picture made from a logo that is too large or no PNG.</summary>
    public static void RequirePng(byte[] content)
    {
        if (content.Length > LogoUpload.SIZE_LIMIT || !IsPng(content))
            throw new RefusedException(Refusal.InvalidLogo);
    }

    private static bool IsPng(byte[] content) =>
        content.Length > PNG_MIN_LENGTH && BinaryPrimitives.ReadUInt64BigEndian(content) == PNG_SIGNATURE;

    private static bool IsSvg(byte[] content)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(new MemoryStream(content), settings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != SVG_ROOT || reader.NamespaceURI != SVG_NAMESPACE)
                return false;

            while (reader.Read())
            {
            }

            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }
}
