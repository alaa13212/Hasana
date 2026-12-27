namespace Hasana.Application.Attachments;

/// <summary>A file that arrived for a text that is not posted yet.</summary>
public readonly record struct UploadedFile(long Id, string Name, long Size);
