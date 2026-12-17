namespace Hasana.Infrastructure.Attachments;

/// <summary>A file that could not be scanned this time, for the reason the message gives.</summary>
internal sealed class ScanRefusedException(string message) : Exception(message);
