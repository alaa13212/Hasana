namespace Hasana.Server.Client.Viewing;

/// <summary>How asking the server about the file open in the Attachment viewer ended.</summary>
internal enum FileReadOutcome
{
    Answered,

    /// <summary>The reader may not open the file any more.</summary>
    Refused,

    /// <summary>The server failed or did not answer in time.</summary>
    Failed,

    /// <summary>The reader left the file first.</summary>
    Left,
}
