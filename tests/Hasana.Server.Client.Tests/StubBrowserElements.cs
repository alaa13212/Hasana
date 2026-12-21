using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserElements" /> that counts the times text was selected.</summary>
internal sealed class StubBrowserElements : IBrowserElements
{
    public int Selections { get; private set; }

    /// <summary>The ids of the dialogs the page closed.</summary>
    public List<string> ClosedDialogs { get; } = new();

    /// <summary>The ids of the elements the page scrolled into view.</summary>
    public List<string> Shown { get; } = new();

    public Task SelectTextAsync(string elementId)
    {
        Selections++;
        return Task.CompletedTask;
    }

    public Task SubmitOnEnterAsync(string elementId) => Task.CompletedTask;

    public Task AutoSaveAsync(string elementId) => Task.CompletedTask;

    public Task FocusAsync(string elementId) => Task.CompletedTask;

    public Task FocusIfLostAsync(string elementId) => Task.CompletedTask;

    public Task CloseDialogAsync(string elementId)
    {
        ClosedDialogs.Add(elementId);
        return Task.CompletedTask;
    }

    public Task ScrollIntoViewAsync(string elementId)
    {
        Shown.Add(elementId);
        return Task.CompletedTask;
    }

    public Task EnableResizingAsync(string elementId) => Task.CompletedTask;
}
