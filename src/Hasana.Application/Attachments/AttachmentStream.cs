namespace Hasana.Application.Attachments;

/// <summary>A stored file read from <paramref name="Content" />, which the receiver disposes.</summary>
public sealed record AttachmentStream(Stream Content) : AttachmentSourceBase;
