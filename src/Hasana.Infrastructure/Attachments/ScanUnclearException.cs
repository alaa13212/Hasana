namespace Hasana.Infrastructure.Attachments;

/// <summary>A scan that failed while the scanner did not scan clean content either, which leaves open whether the file is at fault.</summary>
internal sealed class ScanUnclearException(string message, Exception scannerFailure) : Exception(message, scannerFailure);
