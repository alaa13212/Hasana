namespace Hasana.Application.Attachments;

/// <summary>The job that has the file under <paramref name="Key" /> scanned for malware, queued again until the file has a scan state to keep.</summary>
/// <param name="Key">The storage key of the file's content.</param>
/// <param name="Failures">How often the scanner answered with an error or the content was missing.</param>
public sealed record ScanAttachment(string Key, int Failures = 0);
