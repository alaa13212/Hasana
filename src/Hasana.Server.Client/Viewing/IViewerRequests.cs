namespace Hasana.Server.Client.Viewing;

/// <summary>Carries each ask to open a file to the Attachment viewer.</summary>
public interface IViewerRequests
{
    /// <summary>Raised with the id of the attachment to open.</summary>
    event EventHandler<long>? Requested;

    void Open(long attachmentId);
}
