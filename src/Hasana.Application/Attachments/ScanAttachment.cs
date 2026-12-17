namespace Hasana.Application.Attachments;

/// <summary>The job that has the file under <paramref name="Key" /> scanned for malware, queued again until the file has a scan state to keep.</summary>
/// <param name="Key">The storage key of the file's content.</param>
/// <param name="Refusals">How often the file was refused or its content found missing.</param>
public sealed record ScanAttachment(string Key, int Refusals = 0);
