using System.Xml;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Reads SVG pictures, which may be broken or hostile.</summary>
internal static class SvgReader
{
    private const string NAMESPACE = "http://www.w3.org/2000/svg";
    private const string ROOT = "svg";

    /// <summary>The most characters the entities of a file may expand to.</summary>
    private const long ENTITY_LIMIT = 1024 * 1024;

    /// <summary>Whether <paramref name="content" /> is a whole SVG picture.</summary>
    public static bool IsSvg(byte[] content)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = ENTITY_LIMIT };
        try
        {
            using XmlReader reader = XmlReader.Create(new MemoryStream(content), settings);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != ROOT || reader.NamespaceURI != NAMESPACE)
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
