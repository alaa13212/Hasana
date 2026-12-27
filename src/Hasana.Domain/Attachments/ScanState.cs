namespace Hasana.Domain.Attachments;

/// <summary>Where a file stands with the malware scanner; only a ready one is handed out.</summary>
public enum ScanState
{
    /// <summary>Scanned and clean, or never to be scanned: a link, or a file uploaded while scanning was off.</summary>
    Ready,

    /// <summary>Waiting for the scanner's answer.</summary>
    Scanning,

    /// <summary>Found to hold malware; its content is deleted.</summary>
    Infected,

    /// <summary>Refused by the scanner, such as one over its size limit, or tried without success: the scanner kept failing on it or its content is missing.</summary>
    Unscannable,
}
