namespace Hasana.Application.Attachments;

/// <summary>Where a stored file is read from: a stream, or a signed link to the storage.</summary>
public sealed record AttachmentSource
{
    /// <summary>The file, which the receiver disposes; null when it is read through <see cref="Link" />.</summary>
    public Stream? Content { get; private init; }

    /// <summary>The signed address of the file in the storage; null when it is read from <see cref="Content" />.</summary>
    public Uri? Link { get; private init; }

    private AttachmentSource()
    {
    }

    public static AttachmentSource Of(Stream content) => new() { Content = content };

    public static AttachmentSource At(Uri link) => new() { Link = link };
}
