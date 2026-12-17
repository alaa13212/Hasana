namespace Hasana.Application.Attachments;

/// <summary>
///     Where a stored file is read from: either <paramref name="Content" />, a stream the receiver disposes, or
///     <paramref name="Link" />, a signed address of the storage.
/// </summary>
public sealed record AttachmentSource(Stream? Content, Uri? Link);
