namespace Hasana.Domain.Attachments;

/// <summary>How a browser is given a file.</summary>
public enum AttachmentDisplay
{
    Download,

    /// <summary>A picture shown in the page.</summary>
    Image,

    /// <summary>A PDF, audio or video the browser opens itself.</summary>
    Browser,
}
