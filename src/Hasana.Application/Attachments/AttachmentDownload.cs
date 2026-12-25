namespace Hasana.Application.Attachments;

/// <summary>A file to hand out: the key it is kept under and the content type and Content-Disposition it is served with.</summary>
public sealed record AttachmentDownload(string Key, string ContentType, string Disposition)
{
    /// <summary>The Cache-Control a file is served with.</summary>
    public const string CACHE_CONTROL = "private, no-store";

    /// <summary>How long a link that gives a file to whoever holds it works, signed for the storage or made by Hasana.</summary>
    public static readonly TimeSpan LINK_LIFETIME = TimeSpan.FromMinutes(60);
}
