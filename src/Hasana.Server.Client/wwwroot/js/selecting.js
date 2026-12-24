import { isMac, isTyping, ROW_NAME } from "./shortcuts.js";

const SELECTED = "data-selected";
const TOUCH = "touch";

/** What a click acts on itself inside a row, or in what a row opens over the page. */
const OWN_CLICK = "a, button, input, select, textarea, label, summary, audio, video, [role=button], [contenteditable], [data-drag-handle], .dropdown-content, [popover], dialog";

/**
 * Tells the receiver of clicks on the marked rows and their names: one with Ctrl, or Cmd on a Mac, toggles a row, one with Shift extends to it, and a
 * plain one is told while rows are selected. The returned handle marks rows and stops listening.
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
