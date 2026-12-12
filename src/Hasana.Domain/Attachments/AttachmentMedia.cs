namespace Hasana.Domain.Attachments;

/// <summary>The content type a file is served as and how a browser is given it, decided by the file name's extension.</summary>
public readonly record struct AttachmentMedia(string ContentType, AttachmentDisplay Display)
{
    private const string PDF_EXTENSION = ".pdf";

    private static readonly AttachmentMedia UNKNOWN = new("application/octet-stream", AttachmentDisplay.Download);

    private static readonly Dictionary<string, AttachmentMedia> KNOWN = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = Image("image/png"),
        [".jpg"] = Image("image/jpeg"),
        [".jpeg"] = Image("image/jpeg"),
        [".gif"] = Image("image/gif"),
        [".webp"] = Image("image/webp"),
        [".bmp"] = Image("image/bmp"),
        [".avif"] = Image("image/avif"),
        [PDF_EXTENSION] = Opened("application/pdf"),
        [".mp3"] = Opened("audio/mpeg"),
        [".m4a"] = Opened("audio/mp4"),
        [".aac"] = Opened("audio/aac"),
        [".wav"] = Opened("audio/wav"),
        [".oga"] = Opened("audio/ogg"),
        [".ogg"] = Opened("audio/ogg"),
        [".opus"] = Opened("audio/ogg"),
        [".flac"] = Opened("audio/flac"),
        [".mp4"] = Opened("video/mp4"),
        [".m4v"] = Opened("video/mp4"),
        [".webm"] = Opened("video/webm"),
        [".ogv"] = Opened("video/ogg"),
        [".mov"] = Opened("video/quicktime"),
    };

    /// <summary>Whether it is a PDF.</summary>
    public bool IsPdf => ContentType == KNOWN[PDF_EXTENSION].ContentType;

    /// <summary>The media of the file called <paramref name="name" />; a download of unknown content for any other extension.</summary>
    public static AttachmentMedia Of(string name) => KNOWN.GetValueOrDefault(Path.GetExtension(name), UNKNOWN);

    private static AttachmentMedia Image(string contentType) => new(contentType, AttachmentDisplay.Image);

    private static AttachmentMedia Opened(string contentType) => new(contentType, AttachmentDisplay.Browser);
}
