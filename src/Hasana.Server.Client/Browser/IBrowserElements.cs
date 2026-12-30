
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What the browser does to single elements of the page: focus, selection, dialogs and pane widths.</summary>
public interface IBrowserElements
{
    /// <summary>Moves focus to the text input with <paramref name="elementId" /> and selects all its text.</summary>
    Task SelectTextAsync(string elementId);

    /// <summary>Moves focus to the text input with <paramref name="elementId" /> and selects all its text, unless on a phone; says whether it did.</summary>
    Task<bool> WriteUnlessPhoneAsync(string elementId);

    /// <summary>Makes Enter in the text box with <paramref name="elementId" /> send its form instead of starting a new line.</summary>
    Task SubmitOnEnterAsync(string elementId);

    /// <summary>
    ///     Sends each form marked autosave inside the element with <paramref name="elementId" /> once focus leaves it with a changed answer.
    /// </summary>
    Task AutoSaveAsync(string elementId);

    /// <summary>Has a click on the text in the section with <paramref name="elementId" /> press the button its <c>data-edit-by</c> names, while it names one.</summary>
    Task OpenOnClickAsync(string elementId);

    /// <summary>
    ///     Keeps the row with <paramref name="elementId" /> on one line, now and as its width or content changes: items that do not fit are hidden
    ///     and its <c>overflow-more</c> button shows.
    /// </summary>
    Task FoldOverflowAsync(string elementId);

    /// <summary>Moves focus to the element with <paramref name="elementId" />.</summary>
    Task FocusAsync(string elementId);

    /// <summary>Notes which element has the focus, for <see cref="FocusUnlessMovedAsync" /> and <see cref="SelectTextUnlessMovedAsync" />.</summary>
    Task NoteFocusAsync();

    /// <summary>Moves focus to the element with <paramref name="elementId" /> unless the person moved it from the noted element to another since.</summary>
    Task FocusUnlessMovedAsync(string elementId);

    /// <summary>Moves focus to the text input with <paramref name="elementId" /> and selects all its text, unless the person moved the focus from the noted element to another since.</summary>
    Task SelectTextUnlessMovedAsync(string elementId);

    /// <summary>Notes where the caret of the text input with <paramref name="elementId" /> is, for the input with the same id that is about to take its place; nothing unless it is being written in.</summary>
    Task NoteCaretAsync(string elementId);

    /// <summary>Moves focus to the text input with <paramref name="elementId" /> and puts the caret noted for it there, unless none was noted or another input is being written in.</summary>
    Task PutCaretBackAsync(string elementId);

    /// <summary>Moves focus to the row at <paramref name="place" />, counted from 0, of the list with <paramref name="listId" />.</summary>
    Task FocusRowAsync(string listId, int place);

    /// <summary>
    ///     Presses the control with <paramref name="elementId" /> as a click would and leaves focus on it, showing it first when its row hid it for want
    ///     of room; false when there is none to press.
    /// </summary>
    Task<bool> PressAsync(string elementId);

    /// <summary>Presses the control with <paramref name="elementId" /> as a click would and leaves focus on it; false when the page shows none to press.</summary>
    Task<bool> PressShownAsync(string elementId);

    /// <summary>Moves focus to the element with <paramref name="elementId" /> unless another element has it, and leaves the page where it is.</summary>
    Task FocusIfLostAsync(string elementId);

    /// <summary>
    ///     Shows the whole menu with <paramref name="elementId" />: above what opened it when only that side has the room, and below it otherwise, and
    ///     lined up with the end of what opened it when it would run off the window from its start; one that is a popover is over everything, moved until all of it is in
    ///     the window, and one marked <c>data-phone-sheet</c> is a sheet on a phone.
    /// </summary>
    Task ShowMenuAsync(string elementId);

    /// <summary>Scrolls the element with <paramref name="elementId" /> sideways until <paramref name="left" /> pixels of what it holds are past its left edge.</summary>
    Task ScrollSidewaysToAsync(string elementId, int left);

    /// <summary>Scrolls the element with <paramref name="elementId" /> sideways by <paramref name="pixels" /> from where it is, to the left when negative.</summary>
    Task ScrollSidewaysByAsync(string elementId, int pixels);

    /// <summary>
    ///     Scrolls the element with <paramref name="elementId" /> to its opening once, as soon as it is in sight and has one: the element its
    ///     <c>data-opens-on</c> names at its top, or as many pixels as its <c>data-opens-at</c> says past its left edge. An element opened
    ///     at its top stays there while those beside it change their height, until the person presses, scrolls or types.
    /// </summary>
    Task ScrollToOpeningAsync(string elementId);

    /// <summary>Opens the dialog with <paramref name="elementId" /> over the page.</summary>
    Task ShowDialogAsync(string elementId);

    /// <summary>Scrolls the page until the element with <paramref name="elementId" /> is at its top.</summary>
    Task ScrollIntoViewAsync(string elementId);

    /// <summary>Scrolls the least that shows the whole element with <paramref name="elementId" />.</summary>
    Task RevealAsync(string elementId);

    /// <summary>Scrolls the page until the element with <paramref name="elementId" /> is at its top and moves focus to it.</summary>
    Task GoToAsync(string elementId);

    /// <summary>
    ///     Moves focus to the first refused answer of the form with <paramref name="formId" />, or to the refusal of the whole form when none is refused, and scrolls it into sight;
    ///     nothing while the person writes elsewhere, or once they have left a form that saves by itself.
    /// </summary>
    Task GoToRefusalAsync(string formId);

    /// <summary>Moves focus from a refusal of the form with <paramref name="formId" /> to its submit button, or to its first answer when it shows none; nothing while focus is elsewhere.</summary>
    Task LeaveRefusalAsync(string formId);

    /// <summary>Waits until any of the element with <paramref name="elementId" /> is in sight; false when the page shows none, or takes it away first.</summary>
    Task<bool> WaitUntilInSightAsync(string elementId);

    /// <summary>Closes every open dialog and takes focus off what was being written, which saves it where leaving it does.</summary>
    Task LeaveDialogsAsync();

    /// <summary>Closes the dialog with <paramref name="elementId" />.</summary>
    Task CloseDialogAsync(string elementId);

    /// <summary>
    ///     Runs <paramref name="neared" /> each time the element with <paramref name="elementId" /> is scrolled near the element in it that its
    ///     <c>data-more</c> names, while there is one, until the returned handle is disposed.
    /// </summary>
    Task<IAsyncDisposable> WatchMoreAsync(string elementId, Func<Task> neared);

    /// <summary>Runs <paramref name="neared" /> each time <paramref name="element" /> is in the window or near it, once at a time and with the page drawn in between, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchNearingAsync(ElementReference element, Func<Task> neared);

    /// <summary>Lets the separator with <paramref name="elementId" /> resize the pane it sits in, keeping the width on this device.</summary>
    Task EnableResizingAsync(string elementId);
}
