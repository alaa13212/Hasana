using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>The job that has the file with the storage key <paramref name="Key" /> scanned for malware, queued again until the file has a scan state to keep.</summary>
/// <param name="Failures">How often the scan or, once there is an answer, recording it failed.</param>
/// <param name="Answer">What the scan found; null before it.</param>
public sealed record ScanAttachment(string Key, int Failures = 0, ScanState? Answer = null);
