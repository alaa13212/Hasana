using Hasana.Domain.Attachments;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Attachments;

/// <summary>An address that gives a file to whoever opens it until <paramref name="ExpiresAt" />, without signing in.</summary>
public sealed record AttachmentLink(string Name, long Size, string Url, DateTimeOffset ExpiresAt)
{
    /// <summary>The link to <paramref name="file" /> that <paramref name="target" /> names.</summary>
    public static AttachmentLink To(Attachment file, AttachmentLinkTarget target) => new(file.Name, file.Size, target.Url, target.ExpiresAt);
}
