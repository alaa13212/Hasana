import { keepOpening } from "./page.js";

/** What a click acts on itself. */
const INTERACTIVE = "a, button, input, summary, audio, video";

/** A dialog that stands over what is being written and gives focus back to it. */
export const INTERLUDE = "[data-interlude]";

/** Moves focus to the text input with this id and selects all its text. */
export function selectText(elementId) {
    const element = document.getElementById(elementId);
    element.focus();
    element.select();
}

/** Makes Enter in the text box with this id send its form, with what was typed, instead of starting a new line. */
export function submitOnEnter(elementId) {
    const element = document.getElementById(elementId);
    element?.addEventListener("keydown", event => {
        if (event.key !== "Enter" || event.ctrlKey || event.metaKey || event.isComposing)
            return;

        event.preventDefault();
        element.dispatchEvent(new Event("change", { bubbles: true }));
        element.form.requestSubmit();
    });
}

/**
 * Sends a form marked autosave inside the element with this id once focus leaves the form with a changed answer, or with any answer
 * when marked data-send-on-leave, so text saves when editing ends. A formatted text stays open while the person is in
 * another window. A form that waits for a file on its way into its text gets a reset event, which clears nothing, when the person returns to it,
 * unless they sent it themselves. A click on a text marked data-edit-by presses the button it names.
 */
export function autoSave(elementId) {
    const root = document.getElementById(elementId);
    if (!root || root.dataset.autoSave)
        return;

    root.dataset.autoSave = "on";
    const started = new WeakMap();
    const paused = new WeakSet();
    /** What each form was left with: the field that had focus and the answer that field started from. */
    const left = new WeakMap();
    /** The uploads during which the person sent their form themselves. */
    const awaited = new WeakSet();
    let leaving = null;
    root.addEventListener("submit", ({ target }) => {
        const uploads = uploadsIn(target);
        if (uploads && target !== leaving)
            awaited.add(uploads);
    });
    root.addEventListener("focusin", event => {
        const field = fieldOf(event.target);
        if (!paused.delete(field) && field.form?.classList.contains("autosave") && !(field !== event.target && started.has(field)))
            started.set(field, field.value);

        returnTo(field.form);
    });
    root.addEventListener("focusout", event => {
        const field = fieldOf(event.target);
        const form = field.form;
        if (!form?.classList.contains("autosave") || form.contains(event.relatedTarget))
            return;

        if (event.relatedTarget?.closest(INTERLUDE)) {
            paused.add(field);
            return;
        }

        if (event.target.closest(".editor-box") && !document.hasFocus())
            return;

        const start = started.get(field);
        const changed = started.has(field) && start !== field.value;
        started.delete(field);
        if (!changed && !("sendOnLeave" in form.dataset && document.hasFocus()))
            return;

        left.set(form, { field, start });
        field.dispatchEvent(new Event("change", { bubbles: true }));
        leaving = form;
        form.requestSubmit();
        leaving = null;
    });
    root.addEventListener("click", event => {
        const section = event.target.closest("[data-edit-by]");
        const text = section?.querySelector(".rich-text");
        if (!text)
            return;

        const pressed = event.target.closest(INTERACTIVE);
        const button = document.getElementById(section.dataset.editBy);
        if (pressed && pressed === button && event.isTrusted)
            keepOpening(text, null);

        if (pressed || !getSelection().isCollapsed)
            return;

        keepOpening(text, { x: event.clientX, y: event.clientY });
        button?.click();
    });

    function returnTo(form) {
        const { field, start } = left.get(form) ?? {};
        left.delete(form);
        const uploads = field && uploadsIn(form);
        if (!uploads || awaited.has(uploads))
            return;

        started.set(field, start);
        form.dispatchEvent(new Event("reset", { bubbles: true }));
    }
}

/** The list of files on their way into the texts of form; null when there are none. */
function uploadsIn(form) {
    return form.querySelector(".editor-uploads");
}

/** What holds the answer that is given in element: the text box of a formatted editor, or the element itself. */
function fieldOf(element) {
    return element.closest(".ProseMirror")?.textArea ?? element;
}

/**
 * Keeps the row with this id on one line, now and as its width or content changes: items that do not fit are marked data-folded, and its
 * overflow-more button is marked data-folded while everything fits. A row without that button shows everything.
 */
export function foldOverflow(elementId) {
    const row = document.getElementById(elementId);
    if (!row)
        return;

    new ResizeObserver(fit).observe(row);
    new MutationObserver(fit).observe(row, { childList: true, subtree: true, characterData: true });

    function fit() {
        const more = row.querySelector(":scope > .overflow-more");
        for (const child of row.children)
            child.removeAttribute("data-folded");

        row.dataset.fitted = "";
        if (!more)
            return;

        const gap = parseFloat(getComputedStyle(row).columnGap) || 0;
        const items = [...row.children].filter(child => child !== more && !child.matches("[role=alert], dialog, .sr-only") && child.offsetWidth > 0);
        const widthOf = item => item.getBoundingClientRect().width + gap;
        const available = row.clientWidth + gap;
        if (items.reduce((total, item) => total + widthOf(item), 0) <= available) {
            more.dataset.folded = "";
            return;
        }

        let left = available - widthOf(more);
        for (const item of items) {
            left -= widthOf(item);
            if (left < 0)
                item.dataset.folded = "";
        }
    }

    fit();
}

/** Moves focus to the element with this id unless another element has it. */
export function focusIfLost(elementId) {
    if (!document.activeElement || document.activeElement === document.body)
        focus(elementId);
}

/** Presses the control with this id as a click would and leaves focus on it, showing it first when its row folded it away. Returns whether there was one to press. */
export function press(elementId) {
    const control = document.getElementById(elementId);
    if (!control || control.disabled)
        return false;

    const folded = control.closest("[data-folded]");
    folded?.removeAttribute("data-folded");
    folded?.parentElement.querySelector(":scope > .overflow-more")?.click();
    control.focus();
    control.click();
    return true;
}

/** Moves focus to the element with this id. */
export function focus(elementId) {
    document.getElementById(elementId)?.focus();
}

/**
 * Shows the whole menu with this id: above what opened it when only that side has the room, and below it otherwise, and lined up with the end
 * of what opened it when it would run off the window from its start.
 */
export function showMenu(elementId) {
    const menu = document.getElementById(elementId);
    const opener = menu?.parentElement.getBoundingClientRect();
    if (!opener)
        return;

    const isTooLow = opener.bottom + menu.offsetHeight > window.innerHeight;
    menu.classList.toggle("is-above", isTooLow && opener.top - menu.offsetHeight > (document.querySelector(".app-topbar")?.offsetHeight ?? 0));
    menu.classList.remove("is-at-end");
    const { left, right } = menu.getBoundingClientRect();
    menu.classList.toggle("is-at-end", left < 0 || right > document.documentElement.clientWidth);
    menu.scrollIntoView({ block: "nearest" });
}

/** Scrolls the element with this id sideways until this many pixels of what it holds are past its left edge. */
export function scrollSidewaysTo(elementId, left) {
    document.getElementById(elementId)?.scrollTo({ left });
}

/** Scrolls the element with this id sideways by this many pixels, to the left when negative. */
export function scrollSidewaysBy(elementId, left) {
    document.getElementById(elementId)?.scrollBy({ left });
}

/**
 * Scrolls the element with this id to its opening once, as soon as it is in sight and has one: the element its data-opens-on
 * names at its top, or as many pixels as its data-opens-at says past its left edge.
 */
export function scrollToOpening(elementId) {
    const element = document.getElementById(elementId);
    if (!element)
        return;

    const sizes = new ResizeObserver(open);
    const openings = new MutationObserver(open);
    sizes.observe(element);
    openings.observe(element, { attributeFilter: ["data-opens-on", "data-opens-at"] });

    function open() {
        const { opensOn, opensAt } = element.dataset;
        const item = opensOn && document.getElementById(opensOn);
        if (!element.clientHeight || !(item || opensAt))
            return;

        sizes.disconnect();
        openings.disconnect();
        if (item)
            element.scrollBy({ top: item.getBoundingClientRect().top - element.getBoundingClientRect().top - element.clientTop });
        else
            element.scrollTo({ left: Number(opensAt) });
    }

    open();
}

/** Opens the dialog with this id over the page. */
export function showDialog(elementId) {
    const dialog = document.getElementById(elementId);
    if (!dialog || dialog.open)
        return;

    if (dialog.matches(INTERLUDE))
        keepCaret(dialog);

    dialog.showModal();
}

/** Puts the caret or marked text of the field being written in back once the dialog closes and focus returns there, which moves it to the start. */
function keepCaret(dialog) {
    const field = document.activeElement;
    const { selectionStart, selectionEnd, selectionDirection } = field;
    const { anchorNode, anchorOffset, focusNode, focusOffset } = getSelection();
    dialog.addEventListener("close", () => {
        if (document.activeElement !== field)
            return;

        if (typeof selectionStart === "number")
            field.setSelectionRange(selectionStart, selectionEnd, selectionDirection);
        else if (field.isContentEditable && field.contains(anchorNode) && field.contains(focusNode))
            getSelection().setBaseAndExtent(anchorNode, anchorOffset, focusNode, focusOffset);
    }, { once: true });
}

/** Scrolls the page until the element with this id is at its top, at once for whoever asked for less motion. */
export function scrollIntoView(elementId) {
    const behavior = matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
    document.getElementById(elementId)?.scrollIntoView({ block: "start", behavior });
}

/** Scrolls the least that shows the whole element with this id. */
export function reveal(elementId) {
    document.getElementById(elementId)?.scrollIntoView({ block: "nearest" });
}

/** Closes every open dialog, the one on top first, and takes focus off what was being written, which saves it where leaving it does. */
export function leaveDialogs() {
    for (const dialog of [...document.querySelectorAll("dialog[open]")].reverse())
        dialog.close();

    document.activeElement?.blur();
}

/** Closes the dialog with this id. */
export function closeDialog(elementId) {
    document.getElementById(elementId)?.close();
}

const PANE_WIDTH = "--task-pane-width";
const PANE_WIDTH_KEY = "hasana.task-pane-width";
const KEY_STEP_PX = 24;

/** Lets the separator with this id resize the pane it sits in, by dragging or with the arrow keys, and keeps the width on this device. A double click puts the first width back. */
export function enableResizing(separatorId) {
    const separator = document.getElementById(separatorId);
    if (!separator)
        return;

    const pane = separator.parentElement;
    const root = document.documentElement;
    const isRightToLeft = getComputedStyle(pane).direction === "rtl";
    const stored = readWidth();
    if (stored)
        root.style.setProperty(PANE_WIDTH, stored);

    function resize(width) {
        root.style.setProperty(PANE_WIDTH, `${Math.round(width)}px`);
    }

    separator.addEventListener("pointerdown", event => {
        event.preventDefault();
        separator.setPointerCapture(event.pointerId);
    });
    separator.addEventListener("pointermove", event => {
        if (!separator.hasPointerCapture(event.pointerId))
            return;

        const { left, right } = pane.getBoundingClientRect();
        resize(isRightToLeft ? event.clientX - left : right - event.clientX);
    });
    separator.addEventListener("lostpointercapture", () => storeWidth(root.style.getPropertyValue(PANE_WIDTH)));
    separator.addEventListener("keydown", event => {
        if (event.key !== "ArrowLeft" && event.key !== "ArrowRight")
            return;

        event.preventDefault();
        const isWider = (event.key === "ArrowLeft") !== isRightToLeft;
        resize(pane.getBoundingClientRect().width + (isWider ? KEY_STEP_PX : -KEY_STEP_PX));
        storeWidth(root.style.getPropertyValue(PANE_WIDTH));
    });
    separator.addEventListener("dblclick", () => {
        root.style.removeProperty(PANE_WIDTH);
        storeWidth("");
    });
}

/** The width kept on this device, or null when there is none or storage is blocked. */
function readWidth() {
    try {
        return localStorage.getItem(PANE_WIDTH_KEY);
    } catch {
        return null;
    }
}

function storeWidth(width) {
    try {
        localStorage.setItem(PANE_WIDTH_KEY, width);
    } catch {
        return;
    }
}
