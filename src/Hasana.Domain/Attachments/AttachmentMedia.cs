namespace Hasana.Domain.Attachments;

/// <summary>The content type a file is served as and how a browser is given it, decided by the file name's extension.</summary>
public readonly record struct AttachmentMedia(string ContentType, AttachmentDisplay Display)
{
    private const string PDF_EXTENSION = ".pdf";
    private const string SVG_EXTENSION = ".svg";
    private const string PICTURE_PREFIX = "image/";
    private const string VIDEO_PREFIX = "video/";
    private const string AUDIO_PREFIX = "audio/";
    private const string FILM_TYPE = "video/mp4";
    private const string PHONE_FILM_TYPE = "video/quicktime";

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
        [SVG_EXTENSION] = Image("image/svg+xml"),
        [PDF_EXTENSION] = Opened("application/pdf"),
        [".mp3"] = Audio("audio/mpeg"),
        [".m4a"] = Audio("audio/mp4"),
        [".aac"] = Audio("audio/aac"),
        [".wav"] = Audio("audio/wav"),
        [".oga"] = Audio("audio/ogg"),
        [".ogg"] = Audio("audio/ogg"),
        [".opus"] = Audio("audio/ogg"),
        [".flac"] = Audio("audio/flac"),
        [".mp4"] = Opened(FILM_TYPE),
        [".m4v"] = Opened(FILM_TYPE),
        [".webm"] = Opened("video/webm"),
        [".ogv"] = Opened("video/ogg"),
        [".mov"] = Opened(PHONE_FILM_TYPE),
    };

    /// <summary>The extensions, each with its dot, of the files that show as pictures.</summary>
    public static IReadOnlyCollection<string> PictureExtensions { get; } = KNOWN.Where(known => known.Value.IsPicture).Select(known => known.Key).ToList();

    /// <summary>Whether it is a PDF.</summary>
    public bool IsPdf => ContentType == KNOWN[PDF_EXTENSION].ContentType;

    /// <summary>Whether it is an SVG drawing, which can hold scripts.</summary>
    public bool IsSvg => ContentType == KNOWN[SVG_EXTENSION].ContentType;

    public bool IsPicture => ContentType.StartsWith(PICTURE_PREFIX, StringComparison.Ordinal);

    public bool IsVideo => ContentType.StartsWith(VIDEO_PREFIX, StringComparison.Ordinal);

    /// <summary>Whether it is a video of a kind that always has moving pictures, not sound alone.</summary>
    public bool IsFilm => ContentType is FILM_TYPE or PHONE_FILM_TYPE;

    public bool IsAudio => ContentType.StartsWith(AUDIO_PREFIX, StringComparison.Ordinal);

    /// <summary>The media of the file called <paramref name="name" />; a download of unknown content for any other extension.</summary>
    public static AttachmentMedia Of(string name) => KNOWN.GetValueOrDefault(Path.GetExtension(name), UNKNOWN);

    /// <summary>Whether the Attachment viewer shows the attachment called <paramref name="name" />: a picture, video or audio file, not a link, which has a <paramref name="url" />.</summary>
    public static bool IsViewable(string name, string? url = null) => url is null && Of(name) is { IsPicture: true } or { IsVideo: true } or { IsAudio: true };

    private static AttachmentMedia Image(string contentType) => new(contentType, AttachmentDisplay.Image);

    private static AttachmentMedia Audio(string contentType) => new(contentType, AttachmentDisplay.Audio);

    private static AttachmentMedia Opened(string contentType) => new(contentType, AttachmentDisplay.Browser);
}
