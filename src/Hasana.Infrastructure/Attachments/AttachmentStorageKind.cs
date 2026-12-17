namespace Hasana.Infrastructure.Attachments;

/// <summary>Where an install keeps attachment files.</summary>
internal enum AttachmentStorageKind
{
    Local,
    S3,
    AzureBlob,
}
