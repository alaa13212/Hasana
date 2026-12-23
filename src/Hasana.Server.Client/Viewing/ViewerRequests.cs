namespace Hasana.Server.Client.Viewing;

internal sealed class ViewerRequests : IViewerRequests
{
    public event EventHandler<long>? Requested;

    public void Open(long attachmentId) => Requested?.Invoke(this, attachmentId);
}
