namespace Hasana.Application.Attachments;

/// <summary>A file to hand out: the key it is kept under and the content type and Content-Disposition it is served with.</summary>
public sealed record AttachmentDownload(string Key, string ContentType, string Disposition)
{
    /// <summary>How long a signed link to a file works.</summary>
    public static readonly TimeSpan LINK_LIFETIME = TimeSpan.FromMinutes(60);
}
