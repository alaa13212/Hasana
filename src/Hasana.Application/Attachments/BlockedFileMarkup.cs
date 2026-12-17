using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>The HTML that stands in rich text for a file that is not ready.</summary>
public static class BlockedFileMarkup
{
    public const string CLASS = "mention mention-blocked";

    /// <summary>The class added for a file shown in place, such as a picture.</summary>
    public const string IMAGE_CLASS = "mention-blocked-image";

    public const string SCAN_ATTRIBUTE = "data-scan";

    public const string CLOSING_TAG = "</span>";

    /// <summary>A regular expression for a placeholder, capturing all before its closing tag and then the file's scan state.</summary>
    public const string PATTERN = $"(<span class=\"{CLASS}(?: {IMAGE_CLASS})?\" {SCAN_ATTRIBUTE}=\"([A-Za-z]+)\">[^<]*){CLOSING_TAG}";

    /// <summary>The tag that opens the placeholder, before the file's name.</summary>
    public static string OpeningTagOf(ScanState scan, bool isImage) =>
        $"<span class=\"{(isImage ? $"{CLASS} {IMAGE_CLASS}" : CLASS)}\" {ScanMarkOf(scan)}>";

    /// <summary>The attribute that says where the file stands.</summary>
    public static string ScanMarkOf(ScanState scan) => $"{SCAN_ATTRIBUTE}=\"{scan}\"";
}
