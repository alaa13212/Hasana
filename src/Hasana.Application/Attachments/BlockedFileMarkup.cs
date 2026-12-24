using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>The HTML that stands in rich text for a file that is not ready.</summary>
public static class BlockedFileMarkup
{
    public const string CLASS = "mention mention-blocked";

    /// <summary>The class added for a file shown in place, such as a picture.</summary>
    public const string IMAGE_CLASS = "mention-blocked-image";

    public const string SCAN_ATTRIBUTE = "data-scan";

    /// <summary>The tags that close the placeholder, after the file's name.</summary>
    public const string CLOSING_TAG = NAME_CLOSING_TAG + ELEMENT_CLOSING_TAG;

    private const string NAME_OPENING_TAG = "<bdi>";
    private const string NAME_CLOSING_TAG = "</bdi>";
    private const string ELEMENT_CLOSING_TAG = "</span>";

    /// <summary>A regular expression for a placeholder, capturing all up to the end of the file's name, then the file's scan state, then its last tag.</summary>
    public const string PATTERN = $"(<span class=\"{CLASS}(?: {IMAGE_CLASS})?\" {SCAN_ATTRIBUTE}=\"([A-Za-z]+)\">{NAME_OPENING_TAG}[^<]*{NAME_CLOSING_TAG})({ELEMENT_CLOSING_TAG})";

    /// <summary>The tags that open the placeholder, before the file's name.</summary>
    public static string OpeningTagOf(ScanState scan, bool isImage) =>
        $"<span class=\"{(isImage ? $"{CLASS} {IMAGE_CLASS}" : CLASS)}\" {ScanMarkOf(scan)}>{NAME_OPENING_TAG}";

    /// <summary>The attribute that says where the file stands.</summary>
    private static string ScanMarkOf(ScanState scan) => $"{SCAN_ATTRIBUTE}=\"{scan}\"";
}
