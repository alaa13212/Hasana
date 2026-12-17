namespace Hasana.Infrastructure.Attachments;

/// <summary>A file that could not be scanned this time, for the reason the message gives.</summary>
internal sealed class ScanFailedException(string message) : Exception(message);
