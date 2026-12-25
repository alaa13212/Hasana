namespace Hasana.Domain.Attachments;

/// <summary>
///     The content type a file is served as and how a browser is given it, decided by the file name's extension; for a file the Attachment
///     viewer shows as text, also the kind of text it holds.
/// </summary>
public readonly record struct AttachmentMedia(string ContentType, AttachmentDisplay Display, AttachmentTextKind? Text = null)
{
    private const string PDF_EXTENSION = ".pdf";
    private const string SVG_EXTENSION = ".svg";
    private const string JSON_EXTENSION = ".json";
    private const string AVIF_TYPE = "image/avif";
    private const string PICTURE_PREFIX = "image/";
    private const string VIDEO_PREFIX = "video/";
    private const string AUDIO_PREFIX = "audio/";
    private const string FILM_TYPE = "video/mp4";
    private const string PHONE_FILM_TYPE = "video/quicktime";

    private const string UNKNOWN_TYPE = "application/octet-stream";

    private static readonly AttachmentMedia UNKNOWN = new(UNKNOWN_TYPE, AttachmentDisplay.Download);

    private static readonly (AttachmentTextKind Kind, string[] Extensions)[] TEXTS =
    [
        (AttachmentTextKind.Plain, [".txt", ".text", ".rst", ".adoc", ".org", ".srt", ".vtt"]),
        (AttachmentTextKind.Markdown, [".md", ".markdown", ".mdown", ".mkd"]),
        (AttachmentTextKind.Table, [".csv", ".tsv"]),
        (AttachmentTextKind.Code,
        [
            ".asm", ".bash", ".bat", ".bib", ".c", ".cc", ".cfg", ".cjs", ".clj", ".cmd", ".coffee", ".conf", ".config", ".cpp", ".cs", ".cshtml", ".csproj", ".css", ".csx",
            ".cts", ".cxx", ".dart", ".diff", ".dockerfile", ".editorconfig", ".env", ".erl", ".ex", ".exs", ".fs", ".fsx", ".fx", ".gd", ".gitattributes", ".gitignore", ".glsl",
            ".go", ".gql", ".gradle", ".graphql", ".groovy", ".h", ".hbs", ".hh", ".hlsl", ".hpp", ".hs", ".htm", ".html", ".hxx", ".ini", ".ipynb", ".java", ".jl", ".js", ".json",
            ".json5", ".jsonc", ".jsonl", ".jsx", ".kt", ".kts", ".less", ".log", ".lua", ".m", ".mjs", ".mk", ".mm", ".mts", ".pas", ".patch", ".php", ".pl", ".plist", ".pm",
            ".po", ".pot", ".properties", ".props", ".proto", ".ps1", ".psd1", ".psm1", ".pug", ".py", ".pyi", ".r", ".razor", ".rb", ".resx", ".rs", ".sass", ".scala", ".scss",
            ".sh", ".shader", ".sln", ".slnx", ".sql", ".svelte", ".swift", ".targets", ".tex", ".tf", ".toml", ".ts", ".tsx", ".vb", ".vue", ".wgsl", ".xaml", ".xhtml", ".xml",
            ".xsd", ".xsl", ".xslt", ".yaml", ".yml", ".zsh",
        ]),
    ];

    private static readonly Dictionary<string, AttachmentMedia> KNOWN = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = Image("image/png"),
        [".jpg"] = Image("image/jpeg"),
        [".jpeg"] = Image("image/jpeg"),
        [".gif"] = Image("image/gif"),
        [".webp"] = Image("image/webp"),
        [".bmp"] = Image("image/bmp"),
        [".avif"] = Image(AVIF_TYPE),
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

    private static readonly Dictionary<string, AttachmentMedia> KNOWN_TEXTS = TEXTS
        .SelectMany(text => text.Extensions, (text, extension) => (Extension: extension, Media: UNKNOWN with { Text = text.Kind }))
        .ToDictionary(text => text.Extension, text => text.Media, StringComparer.OrdinalIgnoreCase);

    /// <summary>The extensions, each with its dot, of the files that show as pictures.</summary>
    public static IReadOnlyCollection<string> PictureExtensions { get; } = KNOWN.Where(known => known.Value.IsPicture).Select(known => known.Key).ToList();

    /// <summary>The extensions, each with its dot, of the files that play as audio.</summary>
    public static IReadOnlyCollection<string> AudioExtensions { get; } = KNOWN.Where(known => known.Value.IsAudio).Select(known => known.Key).ToList();

    /// <summary>Whether it is a PDF.</summary>
    public bool IsPdf => ContentType == KNOWN[PDF_EXTENSION].ContentType;

    /// <summary>Whether it is an SVG drawing, which can hold scripts.</summary>
    public bool IsSvg => ContentType == KNOWN[SVG_EXTENSION].ContentType;

    public bool IsPicture => ContentType.StartsWith(PICTURE_PREFIX, StringComparison.Ordinal);

    /// <summary>Whether a small copy can be made of it: a picture other than an SVG drawing or an AVIF.</summary>
    public bool IsShrinkable => IsPicture && !IsSvg && ContentType != AVIF_TYPE;

    public bool IsVideo => ContentType.StartsWith(VIDEO_PREFIX, StringComparison.Ordinal);

    /// <summary>Whether it is a video of a kind that always has moving pictures, not sound alone.</summary>
    public bool IsFilm => ContentType is FILM_TYPE or PHONE_FILM_TYPE;

    public bool IsAudio => ContentType.StartsWith(AUDIO_PREFIX, StringComparison.Ordinal);

    /// <summary>Whether it shows within Rich text, as a picture or a player, not as a link.</summary>
    public bool IsShownInText => IsPicture || IsAudio;

    /// <summary>Whether the file called <paramref name="name" /> is JSON by its name.</summary>
    public static bool IsJson(string name) => name.EndsWith(JSON_EXTENSION, StringComparison.OrdinalIgnoreCase);

    /// <summary>The media of the file called <paramref name="name" />; a download of unknown content for text and any other extension.</summary>
    public static AttachmentMedia Of(string name)
    {
        string extension = Path.GetExtension(name);
        return KNOWN.TryGetValue(extension, out AttachmentMedia known) ? known : KNOWN_TEXTS.GetValueOrDefault(extension, UNKNOWN);
    }

    /// <summary>As <see cref="Of" />, for a file to be saved whatever its kind.</summary>
    public static AttachmentMedia SavedOf(string name) => Of(name) with { Display = AttachmentDisplay.Download };

    /// <summary>The endings, such as <c>.cs</c>, of the files that hold text of <paramref name="kind" />.</summary>
    public static IReadOnlyList<string> ExtensionsOf(AttachmentTextKind kind) => TEXTS.Single(text => text.Kind == kind).Extensions;

    /// <summary>Whether the Attachment viewer shows the attachment called <paramref name="name" />: a picture, video, audio or text file, not a link, which has a <paramref name="url" />.</summary>
    public static bool IsViewable(string name, string? url = null) => url is null && Of(name) is { IsPicture: true } or { IsVideo: true } or { IsAudio: true } or { Text: not null };

    private static AttachmentMedia Image(string contentType) => new(contentType, AttachmentDisplay.Image);

    private static AttachmentMedia Audio(string contentType) => new(contentType, AttachmentDisplay.Audio);

    private static AttachmentMedia Opened(string contentType) => new(contentType, AttachmentDisplay.Browser);
}
