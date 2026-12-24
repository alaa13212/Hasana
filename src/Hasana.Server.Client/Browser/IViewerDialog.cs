namespace Hasana.Server.Client.Browser;

/// <summary>The dialog of the Attachment viewer in the browser.</summary>
public interface IViewerDialog : IAsyncDisposable
{
    /// <summary>Shows the dialog over the whole window, one step of the browser's Back away from where the person was.</summary>
    Task ShowAsync();

    /// <summary>Moves focus into the open dialog when it was lost.</summary>
    Task KeepFocusAsync();

    /// <summary>Goes back to where the person was, as the browser's Back does.</summary>
    Task LeaveAsync();

    /// <summary>Closes the dialog and leaves the browser's history alone.</summary>
    Task CloseAsync();
}
