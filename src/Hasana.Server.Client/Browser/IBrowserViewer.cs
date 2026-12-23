namespace Hasana.Server.Client.Browser;

/// <summary>The browser's side of the Attachment viewer: the links that open it, its keys, touches and zoom, and its place in the browser's history.</summary>
public interface IBrowserViewer
{
    /// <summary>
    ///     Has clicks on links to viewable files, and what the person does in the dialog with <paramref name="dialogId" />, run
    ///     <paramref name="actions" /> until the returned handle is disposed; null when the browser cannot.
    /// </summary>
    Task<IViewerDialog?> AttachAsync(string dialogId, ViewerActions actions);
}
