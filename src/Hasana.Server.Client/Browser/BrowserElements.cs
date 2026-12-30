using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserElements" /> over <c>js/elements.js</c>.</summary>
internal sealed class BrowserElements(IJSRuntime js) : IBrowserElements
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/elements.js";
    private const string NEARING_MODULE = "./js/nearing.js";
    private const string WATCH_NEARING = "watchNearing";
    private const string SELECT_TEXT = "selectText";
    private const string WRITE_UNLESS_PHONE = "writeUnlessPhone";
    private const string SUBMIT_ON_ENTER = "submitOnEnter";
    private const string AUTO_SAVE = "autoSave";
    private const string OPEN_ON_CLICK = "openOnClick";
    private const string FOLD_OVERFLOW = "foldOverflow";
    private const string FOCUS = "focus";
    private const string NOTE_FOCUS = "noteFocus";
    private const string FOCUS_UNLESS_MOVED = "focusUnlessMoved";
    private const string SELECT_TEXT_UNLESS_MOVED = "selectTextUnlessMoved";
    private const string NOTE_CARET = "noteCaret";
    private const string PUT_CARET_BACK = "putCaretBack";
    private const string FOCUS_ROW = "focusRow";
    private const string FOCUS_IF_LOST = "focusIfLost";
    private const string SHOW_DIALOG = "showDialog";
    private const string CLOSE_DIALOG = "closeDialog";
    private const string SHOW_MENU = "showMenu";
    private const string SCROLL_SIDEWAYS_TO = "scrollSidewaysTo";
    private const string SCROLL_SIDEWAYS_BY = "scrollSidewaysBy";
    private const string SCROLL_TO_OPENING = "scrollToOpening";
    private const string SCROLL_INTO_VIEW = "scrollIntoView";
    private const string PRESS = "press";
    private const string PRESS_SHOWN = "pressShown";
    private const string REVEAL = "reveal";
    private const string GO_TO = "goTo";
    private const string GO_TO_REFUSAL = "goToRefusal";
    private const string LEAVE_REFUSAL = "leaveRefusal";
    private const string WHEN_IN_SIGHT = "whenInSight";
    private const string LEAVE_DIALOGS = "leaveDialogs";
    private const string ENABLE_RESIZING = "enableResizing";
    private const string WATCH_MORE = "watchMore";

    public Task SelectTextAsync(string elementId) => CallAsync(SELECT_TEXT, elementId);

    public Task<bool> WriteUnlessPhoneAsync(string elementId) => AskAsync(WRITE_UNLESS_PHONE, elementId);

    public Task SubmitOnEnterAsync(string elementId) => CallAsync(SUBMIT_ON_ENTER, elementId);

    public Task AutoSaveAsync(string elementId) => CallAsync(AUTO_SAVE, elementId);

    public Task OpenOnClickAsync(string elementId) => CallAsync(OPEN_ON_CLICK, elementId);

    public Task FoldOverflowAsync(string elementId) => CallAsync(FOLD_OVERFLOW, elementId);

    public Task FocusAsync(string elementId) => CallAsync(FOCUS, elementId);

    public Task NoteFocusAsync() => CallAsync(NOTE_FOCUS);

    public Task FocusUnlessMovedAsync(string elementId) => CallAsync(FOCUS_UNLESS_MOVED, elementId);

    public Task SelectTextUnlessMovedAsync(string elementId) => CallAsync(SELECT_TEXT_UNLESS_MOVED, elementId);

    public Task NoteCaretAsync(string elementId) => CallAsync(NOTE_CARET, elementId);

    public Task PutCaretBackAsync(string elementId) => CallAsync(PUT_CARET_BACK, elementId);

    public Task FocusRowAsync(string listId, int place) => CallAsync(FOCUS_ROW, listId, place);

    public Task<bool> PressAsync(string elementId) => AskAsync(PRESS, elementId);

    public Task<bool> PressShownAsync(string elementId) => AskAsync(PRESS_SHOWN, elementId);

    public Task FocusIfLostAsync(string elementId) => CallAsync(FOCUS_IF_LOST, elementId);

    public Task ShowMenuAsync(string elementId) => CallAsync(SHOW_MENU, elementId);

    public Task ScrollSidewaysToAsync(string elementId, int left) => CallAsync(SCROLL_SIDEWAYS_TO, elementId, left);

    public Task ScrollSidewaysByAsync(string elementId, int pixels) => CallAsync(SCROLL_SIDEWAYS_BY, elementId, pixels);

    public Task ScrollToOpeningAsync(string elementId) => CallAsync(SCROLL_TO_OPENING, elementId);

    public Task ShowDialogAsync(string elementId) => CallAsync(SHOW_DIALOG, elementId);

    public Task ScrollIntoViewAsync(string elementId) => CallAsync(SCROLL_INTO_VIEW, elementId);

    public Task CloseDialogAsync(string elementId) => CallAsync(CLOSE_DIALOG, elementId);

    public Task RevealAsync(string elementId) => CallAsync(REVEAL, elementId);

    public Task GoToAsync(string elementId) => CallAsync(GO_TO, elementId);

    public Task GoToRefusalAsync(string formId) => CallAsync(GO_TO_REFUSAL, formId);

    public Task LeaveRefusalAsync(string formId) => CallAsync(LEAVE_REFUSAL, formId);

    public Task<bool> WaitUntilInSightAsync(string elementId) => AskAsync(WHEN_IN_SIGHT, elementId);

    public Task LeaveDialogsAsync() => CallAsync(LEAVE_DIALOGS);

    public Task EnableResizingAsync(string elementId) => CallAsync(ENABLE_RESIZING, elementId);

    public async Task<IAsyncDisposable> WatchMoreAsync(string elementId, Func<Task> neared)
    {
        DotNetObjectReference<NearedListener> listener = DotNetObjectReference.Create(new NearedListener(neared));
        return new ScriptWatch(await new ScriptModule(js, MODULE).TryCallAsync<IJSObjectReference>(WATCH_MORE, elementId, listener), listener);
    }

    public async Task<IAsyncDisposable> WatchNearingAsync(ElementReference element, Func<Task> neared)
    {
        DotNetObjectReference<NearedListener> listener = DotNetObjectReference.Create(new NearedListener(neared));
        return new ScriptWatch(await new ScriptModule(js, NEARING_MODULE).TryCallAsync<IJSObjectReference>(WATCH_NEARING, element, listener), listener);
    }

    private async Task<bool> AskAsync(string function, string elementId)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            return await module.InvokeAsync<bool>(function, elementId);
        }
        catch (JSException)
        {
            return false;
        }
    }

    private async Task CallAsync(string function, params object[] arguments)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(function, arguments);
        }
        catch (JSException)
        {
        }
    }
}
