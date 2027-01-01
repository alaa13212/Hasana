import { holdCaret, leaveDialogs } from "./elements.js";

/** What covers the page, so that only what opens over it can be used. */
const COVERS = "dialog[open], [popover]:popover-open";

const INTERLUDE = "data-interlude";

/** The keys that move through the list and never the caret. */
const MOVES = ["ArrowDown", "ArrowUp"];

/**
 * Keeps what had the focus before the field of the search box, and keeps the keys its list takes from the browser. The returned handle enters
 * the field, above every open dialog, leaves it for where the person was, or settles there with every dialog closed. The box is a dialog
 * that stands in the page and is opened as one only while something covers the page.
 */
export function attach(box, field) {
    const removal = new AbortController();
    const { signal } = removal;
    let before = null;
    let putCaretBack = null;

    box.addEventListener("pointerdown", note, { capture: true, signal });
    field.addEventListener("focus", ({ relatedTarget }) => {
        if (!relatedTarget || relatedTarget === before || box.contains(relatedTarget))
            return;

        before = relatedTarget;
        putCaretBack = null;
    }, { signal });
    field.addEventListener("keydown", event => {
        if (MOVES.includes(event.key) || isAllResults(event) || (isTab(event) && field.hasAttribute("data-holds-tab")))
            event.preventDefault();
    }, { signal });
    box.addEventListener("cancel", event => {
        if (event.target !== box)
            return;

        event.preventDefault();
        field.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    }, { signal });

    function note() {
        if (!box.contains(document.activeElement))
            hold();
    }

    function hold() {
        before = document.activeElement;
        putCaretBack = holdCaret();
    }

    /** With `isBackInField`, leaving gives the cursor back to the field when it is there now. */
    function enter(isBackInField) {
        if (isBackInField && document.activeElement === field)
            hold();
        else
            note();

        box.setAttribute(INTERLUDE, "");
        if (!box.open && document.querySelector(COVERS))
            box.showModal();

        field.focus({ preventScroll: true });
    }

    function leave() {
        const back = before;
        const restore = putCaretBack;
        before = putCaretBack = null;
        if (box.open)
            box.close();

        const active = document.activeElement;
        const isMoved = active && active !== document.body && active !== back && !box.contains(active);
        if (!isMoved && back?.isConnected && back !== document.body) {
            back.focus({ preventScroll: true });
            restore?.();
        } else if (box.contains(active)) {
            active.blur();
        }

        box.removeAttribute(INTERLUDE);
    }

    /** Ends what the person was writing and closes every dialog, and leaves the cursor in the field when it is there. */
    function settle() {
        const isWriting = document.activeElement === field;
        const { selectionStart, selectionEnd, selectionDirection } = field;
        leave();
        leaveDialogs();
        if (!isWriting)
            return;

        field.focus({ preventScroll: true });
        field.setSelectionRange(selectionStart, selectionEnd, selectionDirection);
    }

    return { enter, leave, settle, remove: () => removal.abort() };
}

function isAllResults({ key, ctrlKey, metaKey }) {
    return key === "Enter" && (ctrlKey || metaKey);
}

function isTab({ key, ctrlKey, metaKey, altKey }) {
    return key === "Tab" && !ctrlKey && !metaKey && !altKey;
}
