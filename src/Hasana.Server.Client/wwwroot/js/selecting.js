import { isMac, isTyping, ROW_NAME } from "./shortcuts.js";

const SELECTED = "data-selected";
const TOUCH = "touch";

/** What a click acts on itself inside a row, or in what a row opens over the page. */
const OWN_CLICK = "a, button, input, select, textarea, label, summary, audio, video, [role=button], [contenteditable], [data-drag-handle], .dropdown-content, [popover], dialog";

/** Where a right click opens the browser's own menu, inside a row or in what a row opens over the page. */
const OWN_MENU = "a, input, textarea, select, audio, video, [contenteditable], .dropdown-content, [popover], dialog";

/** What a right click lands on beside the open menu of a row. */
const ROW_MENU_BACKDROP = ".row-menu > [data-menu-backdrop]";

/**
 * Tells the receiver of clicks on the marked rows and their names: one with Ctrl, or Cmd on a Mac, toggles a row, one with Shift extends to it, and a
 * plain one is told while rows are selected. A right click with the mouse, or the menu key,
 * tells it which row's menu to show and where. The returned handle marks rows and stops listening.
 */
export function listen(receiver) {
    const removal = new AbortController();
    const hasCommand = isMac();
    let rowIds = new Set();
    let selectedIds = new Set();
    let pointer = null;

    const on = (type, handle) => window.addEventListener(type, handle, { capture: true, signal: removal.signal });
    on("pointerdown", event => pointer = event.pointerType);
    on("mousedown", event => {
        if (!event.shiftKey || !isPicked(event))
            return;

        event.preventDefault();
        if (isTyping(document.activeElement))
            document.activeElement.blur();
    });
    on("click", event => {
        const row = pickedRow(event);
        if (!row)
            return;

        if (!event.shiftKey && !hasControl(event)) {
            if (selectedIds.size > 0)
                receiver.invokeMethodAsync("ClickedAsync");

            return;
        }

        if (event.detail === 0)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        receiver.invokeMethodAsync(event.shiftKey ? "ExtendedAsync" : "ToggledAsync", row.id);
    });

    on("contextmenu", event => {
        if (event.shiftKey || (event.pointerType || pointer) === TOUCH)
            return;

        const backdrop = event.target.closest(ROW_MENU_BACKDROP);
        const target = backdrop ? document.elementsFromPoint(event.clientX, event.clientY).find(element => element !== backdrop) : event.target;
        const row = rowOf(target);
        const own = target?.closest(OWN_MENU);
        const isAsked = row && (!own || !row.contains(own) || own.matches(ROW_NAME));
        if (!isAsked && !backdrop)
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        if (isAsked)
            receiver.invokeMethodAsync("MenuAskedAsync", { elementId: row.id, left: event.clientX, top: event.clientY });
        else
            backdrop.click();
    });

    const hasControl = event => hasCommand ? event.metaKey : event.ctrlKey;
    const isPicked = event => pickedRow(event) !== null;

    /** The innermost marked row that the event lands on, outside what acts on a click itself; null for none, for a finger, and with other keys held. */
    function pickedRow(event) {
        if (event.button !== 0 || event.altKey || (event.pointerType || pointer) === TOUCH)
            return null;

        const row = rowOf(event.target);
        const own = event.target.closest(OWN_CLICK);
        return row && (!own || !row.contains(own) || own.matches(ROW_NAME)) ? row : null;
    }

    function rowOf(target) {
        let element = target;
        while (element && !rowIds.has(element.id))
            element = element.parentElement;

        return element;
    }

    function show() {
        for (const row of document.querySelectorAll(`[${SELECTED}]`)) {
            if (!selectedIds.has(row.id))
                row.removeAttribute(SELECTED);
        }

        for (const id of selectedIds) {
            for (const row of document.querySelectorAll(`[id="${CSS.escape(id)}"]`))
                row.setAttribute(SELECTED, "");
        }
    }

    return {
        mark(rows, selected) {
            rowIds = new Set(rows);
            selectedIds = new Set(selected);
            show();
        },
        remove() {
            removal.abort();
            selectedIds = new Set();
            show();
        }
    };
}
