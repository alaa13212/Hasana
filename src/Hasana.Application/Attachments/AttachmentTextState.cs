namespace Hasana.Application.Attachments;

/// <summary>Whether the text of a file is there to show.</summary>
public enum AttachmentTextState
{
    Shown,

    /// <summary>The file holds nothing.</summary>
    Empty,

    /// <summary>The file is over the limits of the Attachment viewer, or its content is larger than its recorded size.</summary>
    TooLarge,

    /// <summary>The file does not hold text.</summary>
    Unreadable,

    /// <summary>The file was not read and worked through in time, or its reader has too many files waiting.</summary>
    TimedOut,
}
