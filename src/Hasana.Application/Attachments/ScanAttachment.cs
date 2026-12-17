namespace Hasana.Application.Attachments;

/// <summary>The job that has the file under <paramref name="Key" /> scanned for malware, queued again until the scanner answers.</summary>
public sealed record ScanAttachment(string Key);
