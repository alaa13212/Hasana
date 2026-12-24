namespace Hasana.Domain.Attachments;

/// <summary>How a browser is given a file.</summary>
public enum AttachmentDisplay
{
    Download,

    /// <summary>A picture shown in the page.</summary>
    Image,

    /// <summary>Audio played in the page.</summary>
    Audio,

    /// <summary>A PDF or video the browser opens itself.</summary>
    Browser,
}
