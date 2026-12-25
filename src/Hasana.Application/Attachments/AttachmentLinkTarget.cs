namespace Hasana.Application.Attachments;

/// <summary>Where a link to a file leads, and until when it works.</summary>
public readonly record struct AttachmentLinkTarget(string Url, DateTimeOffset ExpiresAt);
