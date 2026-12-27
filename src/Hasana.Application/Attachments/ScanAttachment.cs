using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>The job that has the file with the storage key <paramref name="Key" /> scanned for malware and then records the <paramref name="Answer" />, queued again until the file has a scan state to keep.</summary>
/// <param name="Failures">How often the scan or, once there is an answer, recording it failed.</param>
/// <param name="UnclearTries">How many tries in a row failed without showing whether the file or the scanner is at fault.</param>
public sealed record ScanAttachment(string Key, int Failures = 0, ScanState? Answer = null, int UnclearTries = 0);
