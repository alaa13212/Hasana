using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserElements" /> that counts the times text was selected and records what was focused, closed and shown.</summary>
internal sealed class StubBrowserElements : IBrowserElements
{
    private readonly List<Func<Task>> _nearing = [];

    public int Selections { get; private set; }

    /// <summary>What the page runs when what it has not drawn yet comes near the window, in the order it came to wait for that.</summary>
    public IReadOnlyList<Func<Task>> Nearing => _nearing;

    /// <summary>The ids of the elements the page moved focus to, those it moved to only when focus was lost included.</summary>
    public List<string> Focused { get; } = new();

    /// <summary>The ids of the elements that were to have the focus if what had it went, in order.</summary>
    public List<string> FocusedIfLost { get; } = new();

    /// <summary>Whether the person moves the focus elsewhere whenever the page has noted it.</summary>
    public bool IsFocusMoved { get; set; }

    /// <summary>The ids of the text inputs whose caret the page put back after others took their place.</summary>
    public List<string> CaretsPutBack { get; } = new();

    /// <summary>The id of the text input whose caret the page noted; null for none.</summary>
    private string? NotedCaret { get; set; }

    /// <summary>The rows the page moved focus to: the id of their list and their place in it.</summary>
    public List<(string ListId, int Place)> FocusedRows { get; } = new();

    /// <summary>The ids of the dialogs the page closed.</summary>
    public List<string> ClosedDialogs { get; } = new();

    /// <summary>How many times the page closed every dialog.</summary>
    public int DialogsLeft { get; private set; }

    /// <summary>The ids of the dialogs the page opened.</summary>
    public List<string> OpenedDialogs { get; } = new();

    /// <summary>The ids of the elements the page scrolled into view.</summary>
    public List<string> Shown { get; } = new();

    /// <summary>The ids of the elements the page scrolled sideways, with how far from their left edge.</summary>
    public List<(string ElementId, int Left)> ScrolledTo { get; } = new();

    /// <summary>The ids of the elements the page scrolled sideways from where they were, with how far.</summary>
    public List<(string ElementId, int Pixels)> ScrolledBy { get; } = new();

    /// <summary>The ids of the elements the page asked to scroll to their opening once they are in sight.</summary>
    public List<string> Opened { get; } = new();

    /// <summary>The ids of the elements the page scrolled itself to.</summary>
    public List<string> ScrolledInto { get; } = new();

    /// <summary>Clicks the element with the id the page pressed, and says whether it was there; null for a page the test only watches.</summary>
    public Func<string, bool>? OnPress { get; set; }

    /// <summary>What the page runs when a box is scrolled near its end, by the id of the box.</summary>
    public Dictionary<string, Func<Task>> Neared { get; } = new();

    /// <summary>The ids of the controls the page shows, which it presses only then, unless <see cref="OnPress" /> says.</summary>
    public HashSet<string> OnPage { get; } = new();

    /// <summary>The ids of the elements the page moved to the top of the screen and focused.</summary>
    public List<string> GoneTo { get; } = new();

    /// <summary>The ids of the forms whose first refused answer the page moved focus to.</summary>
    public List<string> RefusalsGoneTo { get; } = new();

    /// <summary>The ids of the forms whose refusal the page moved focus off.</summary>
    public List<string> RefusalsLeft { get; } = new();

    /// <summary>The ids of the elements the page waits for to come in sight.</summary>
    public List<string> AwaitedInSight { get; } = new();

    /// <summary>Ends once the elements the page waits for are in sight.</summary>
    public TaskCompletionSource<bool> InSight { get; } = new();

    /// <summary>The ids of the elements the page pressed.</summary>
    public List<string> Pressed { get; } = new();

    /// <summary>The ids of the text inputs the page moved focus to where no phone's keyboard would open.</summary>
    public List<string> Written { get; } = new();

    /// <summary>Whether the screen is a phone's.</summary>
    public bool IsPhone { get; init; }

    /// <summary>Ends once a menu that is shown stands in its place.</summary>
    public Task MenuPlaced { get; init; } = Task.CompletedTask;

    public Task SelectTextAsync(string elementId)
    {
        Selections++;
        return Task.CompletedTask;
    }

    public Task<bool> WriteUnlessPhoneAsync(string elementId)
    {
        if (IsPhone)
            return Task.FromResult(false);

        Written.Add(elementId);
        return Task.FromResult(true);
    }

    public Task SubmitOnEnterAsync(string elementId) => Task.CompletedTask;

    public Task AutoSaveAsync(string elementId) => Task.CompletedTask;

    public Task OpenOnClickAsync(string elementId) => Task.CompletedTask;

    public Task FoldOverflowAsync(string elementId) => Task.CompletedTask;

    public Task FocusAsync(string elementId)
    {
        Focused.Add(elementId);
        return Task.CompletedTask;
    }

    public Task NoteFocusAsync() => Task.CompletedTask;

    public Task FocusUnlessMovedAsync(string elementId) => IsFocusMoved ? Task.CompletedTask : FocusAsync(elementId);

    public Task SelectTextUnlessMovedAsync(string elementId) => IsFocusMoved ? Task.CompletedTask : SelectTextAsync(elementId);

    public Task NoteCaretAsync(string elementId)
    {
        NotedCaret = elementId;
        return Task.CompletedTask;
    }

    public Task PutCaretBackAsync(string elementId)
    {
        if (NotedCaret == elementId)
            CaretsPutBack.Add(elementId);

        NotedCaret = null;
        return Task.CompletedTask;
    }

    public Task FocusRowAsync(string listId, int place)
    {
        FocusedRows.Add((listId, place));
        return Task.CompletedTask;
    }

    public Task<bool> PressAsync(string elementId)
    {
        Pressed.Add(elementId);
        return Task.FromResult(OnPress?.Invoke(elementId) ?? true);
    }

    public Task<bool> PressShownAsync(string elementId)
    {
        bool isShown = OnPress?.Invoke(elementId) ?? OnPage.Contains(elementId);
        if (isShown)
            Pressed.Add(elementId);

        return Task.FromResult(isShown);
    }

    public Task FocusIfLostAsync(string elementId)
    {
        FocusedIfLost.Add(elementId);
        return FocusAsync(elementId);
    }

    public Task ShowDialogAsync(string elementId)
    {
        OpenedDialogs.Add(elementId);
        return Task.CompletedTask;
    }

    public Task CloseDialogAsync(string elementId)
    {
        ClosedDialogs.Add(elementId);
        return Task.CompletedTask;
    }

    public Task RevealAsync(string elementId)
    {
        Shown.Add(elementId);
        return Task.CompletedTask;
    }

    public Task GoToAsync(string elementId)
    {
        GoneTo.Add(elementId);
        return Task.CompletedTask;
    }

    public Task GoToRefusalAsync(string formId)
    {
        RefusalsGoneTo.Add(formId);
        return Task.CompletedTask;
    }

    public Task LeaveRefusalAsync(string formId)
    {
        RefusalsLeft.Add(formId);
        return Task.CompletedTask;
    }

    public Task<bool> WaitUntilInSightAsync(string elementId)
    {
        AwaitedInSight.Add(elementId);
        return InSight.Task;
    }

    public Task LeaveDialogsAsync()
    {
        DialogsLeft++;
        return Task.CompletedTask;
    }

    public Task ShowMenuAsync(string elementId)
    {
        Shown.Add(elementId);
        return MenuPlaced;
    }

    public Task ScrollSidewaysToAsync(string elementId, int left)
    {
        ScrolledTo.Add((elementId, left));
        return Task.CompletedTask;
    }

    public Task ScrollSidewaysByAsync(string elementId, int pixels)
    {
        ScrolledBy.Add((elementId, pixels));
        return Task.CompletedTask;
    }

    public Task ScrollToOpeningAsync(string elementId)
    {
        Opened.Add(elementId);
        return Task.CompletedTask;
    }

    public Task ScrollIntoViewAsync(string elementId)
    {
        ScrolledInto.Add(elementId);
        return Task.CompletedTask;
    }

    public Task<IAsyncDisposable> WatchMoreAsync(string elementId, Func<Task> neared)
    {
        Neared[elementId] = neared;
        return Task.FromResult<IAsyncDisposable>(Stream.Null);
    }

    /// <summary>Brings everything the page has not drawn yet near the window, until all of it is drawn.</summary>
    public async Task NearAllAsync()
    {
        while (_nearing.Count > 0)
            await _nearing[0]();
    }

    public Task<IAsyncDisposable> WatchNearingAsync(ElementReference element, Func<Task> neared)
    {
        _nearing.Add(neared);
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _nearing.Remove(neared)));
    }

    public Task EnableResizingAsync(string elementId) => Task.CompletedTask;
}
