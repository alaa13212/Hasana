using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserViewer" /> whose dialog closes when it is left, and through which a test clicks, swipes and fails files.</summary>
internal sealed class StubBrowserViewer : IBrowserViewer, IViewerDialog
{
    /// <summary>What the page does for the browser; set once the viewer is on the screen.</summary>
    public ViewerActions Actions { get; private set; } = null!;

    public bool IsShown { get; private set; }

    public Task<IViewerDialog?> AttachAsync(string dialogId, ViewerActions actions)
    {
        Actions = actions;
        return Task.FromResult<IViewerDialog?>(this);
    }

    public Task ShowAsync()
    {
        IsShown = true;
        return Task.CompletedTask;
    }

    public Task KeepFocusAsync() => Task.CompletedTask;

    /// <summary>Presses Escape in the dialog, which leaves an open file that holds what is not saved by way of the page.</summary>
    public Task PressEscapeAsync(bool isHeld) => isHeld ? Actions.Leave() : LeaveAsync();

    public Task LeaveAsync() => CloseAsync();

    public Task CloseAsync()
    {
        IsShown = false;
        return Actions.Close();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
