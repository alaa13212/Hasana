import { isPhone, keepOpening } from "./page.js";

/** What a click acts on itself. */
const INTERACTIVE = "a, button, input, summary, audio, video";

/** What an answer of a form is given in. */
const ANSWERS = "input, select, textarea, button, [contenteditable='true']";

/** A dialog that stands over what is being written and gives focus back to it. */
export const INTERLUDE = "[data-interlude]";

/** The least space between a menu over the page and the edge of the window. */
const EDGE_PX = 8;

/** The space between a menu over the page and what opened it. */
const GAP_PX = 6;

/** Marks a menu that is a sheet from the bottom on a phone. */
const PHONE_SHEET = "data-phone-sheet";

/** What a person does that may scroll what they see. */
const ACTS = ["pointerdown", "touchstart", "wheel", "keydown"];

/** Moves focus to the text input with this id and selects all its text, unless on a phone; returns whether it did. */
export function writeUnlessPhone(elementId) {
    if (isPhone() || !document.getElementById(elementId))
        return false;

    selectText(elementId);
    return true;
}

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

/** Ctrl+Enter, or Cmd+Enter, in a text box of a dialog sends its form with what was typed, as it posts a comment. */
globalThis.document?.body?.addEventListener("keydown", event => {
    if (event.key !== "Enter" || !(event.ctrlKey || event.metaKey) || event.isComposing || !event.target.matches("dialog[open] form textarea"))
        return;

    event.preventDefault();
    event.stopPropagation();
    event.target.dispatchEvent(new Event("change", { bubbles: true }));
    event.target.form.requestSubmit();
});

/** Sends a form marked autosave inside the element with this id once focus leaves the form with a changed answer, so text saves when editing ends. */
export function autoSave(elementId) {
    const root = document.getElementById(elementId);
    if (!root || root.dataset.autoSave)
        return;

    root.dataset.autoSave = "on";
    const started = new WeakMap();
    const paused = new WeakSet();
    root.addEventListener("focusin", ({ target }) => {
        if (!paused.delete(target) && target.form?.classList.contains("autosave"))
            started.set(target, target.value);
    });
    root.addEventListener("focusout", ({ target, relatedTarget }) => {
        const form = target.form;
        if (!form?.classList.contains("autosave") || form.contains(relatedTarget))
            return;

        if (relatedTarget?.closest(INTERLUDE)) {
            paused.add(target);
            return;
        }

        const isChanged = started.has(target) && started.get(target) !== target.value;
        started.delete(target);
        if (!isChanged)
            return;

        target.dispatchEvent(new Event("change", { bubbles: true }));
        form.requestSubmit();
    });
}

/** Has a click on the text of the section with this id press the button that its data-edit-by names, while it names one. */
export function openOnClick(sectionId) {
    const section = document.getElementById(sectionId);
    for (const nearing of ["pointerover", "pointerdown", "focusin"]) {
        section?.addEventListener(nearing, () => {
            if (section.dataset.editBy)
                import("./editor.js").catch(() => {});
        }, { passive: true });
    }

    section?.addEventListener("click", event => {
        const text = section.querySelector(".rich-text");
        const button = document.getElementById(section.dataset.editBy);
        if (!text || !button)
            return;

        const pressed = event.target.closest(INTERACTIVE);
        if (pressed && pressed === button && event.isTrusted)
            keepOpening(text, null);

        if (pressed || !getSelection().isCollapsed)
            return;

        keepOpening(text, { x: event.clientX, y: event.clientY });
        button.click();
    });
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
        const items = [...row.children].filter(child => child !== more && !child.matches("[role=alert], dialog, [popover], .sr-only") && child.offsetWidth > 0);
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

/** Moves focus to the element with this id unless another element has it, and leaves the page where it is. */
export function focusIfLost(elementId) {
    if (!document.activeElement || document.activeElement === document.body)
        document.getElementById(elementId)?.focus({ preventScroll: true });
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

/** Presses the control with this id as a click would, leaving focus on it; false when the page shows none to press. */
export function pressShown(elementId) {
    const control = document.getElementById(elementId);
    return control?.checkVisibility({ visibilityProperty: true }) === true && press(elementId);
}

/** Moves focus to the element with this id. */
export function focus(elementId) {
    document.getElementById(elementId)?.focus();
}

/** What had the focus when the page last noted it; null for none. */
let notedFocus = null;

/** Notes what has the focus, for focusUnlessMoved. */
export function noteFocus() {
    notedFocus = document.activeElement;
}

/** Moves focus to the element with this id unless it went from what was noted to something else. */
export function focusUnlessMoved(elementId) {
    if (!takeFocusMoved())
        focus(elementId);
}

/** Moves focus to the text input with this id and selects all its text, unless focus went from what was noted to something else. */
export function selectTextUnlessMoved(elementId) {
    if (!takeFocusMoved() && document.getElementById(elementId))
        selectText(elementId);
}

/** Whether focus went from what was noted to something else; forgets what was noted. */
function takeFocusMoved() {
    const active = document.activeElement;
    const isMoved = active && active !== document.body && active !== notedFocus;
    notedFocus = null;
    return isMoved;
}

/** The id of a text field being written in that something takes the place of, with its caret or marked text; null for none. */
let notedCaret = null;

/** Notes where the caret of the text field with this id is, for the field with the same id that takes its place; nothing unless it is being written in. */
export function noteCaret(elementId) {
    const field = document.activeElement;
    notedCaret = field?.id === elementId ? { elementId, start: field.selectionStart, end: field.selectionEnd, direction: field.selectionDirection } : null;
}

/** Moves focus to the text field with this id and puts the caret noted for it there, unless none was noted or another field is being written in. */
export function putCaretBack(elementId) {
    const noted = notedCaret;
    notedCaret = null;
    if (noted?.elementId !== elementId)
        return;

    focusIfLost(elementId);
    const field = document.activeElement;
    if (field.id === elementId)
        field.setSelectionRange(noted.start, noted.end, noted.direction);
}

/** Moves focus to the row at this place, counted from 0, of the list with this id. */
export function focusRow(listId, place) {
    const row = document.getElementById(listId)?.children[place];
    if (!row)
        return;

    row.tabIndex = -1;
    row.focus();
}

/**
 * Shows the whole menu with this id: above what opened it when only that side has the room, and below it otherwise, and lined up with the end
 * of what opened it when it would run off the window from its start. One that is a popover
 * is shown over everything, with the backdrop before it.
 */
export function showMenu(elementId) {
    const menu = document.getElementById(elementId);
    if (menu?.popover) {
        showOverPage(menu);
        return;
    }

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

/** Shows a popover menu and its backdrop, and keeps all of the menu in the window while it is open. */
function showOverPage(menu) {
    if (menu.matches(":popover-open")) {
        placeOverPage(menu);
        return;
    }

    menu.previousElementSibling.showPopover();
    menu.showPopover();
    placeOverPage(menu);

    const following = new AbortController();
    const { signal } = following;
    const follow = move => {
        if (menu.isConnected)
            move(menu);
        else
            following.abort();
    };
    const sizes = new ResizeObserver(() => follow(takeSize));
    sizes.observe(menu);
    signal.addEventListener("abort", () => sizes.disconnect());
    menu.addEventListener("pointerleave", () => follow(placeAtOpener), { signal });
    window.addEventListener("resize", () => follow(placeOverPage), { signal });
    document.addEventListener("scroll", event => {
        if (!menu.contains(event.target))
            follow(placeOverPage);
    }, { capture: true, passive: true, signal });
}

/** Puts a popover menu below what opened it, or above it when only that side has the room; a sheet on a phone is placed by its styles. */
function placeOverPage(menu) {
    Object.assign(menu.style, { top: "", bottom: "", left: "", right: "" });
    menu.classList.remove("is-above");
    if (menu.hasAttribute(PHONE_SHEET) && isPhone())
        return;

    const opener = menu.parentElement.getBoundingClientRect();
    const { clientWidth, clientHeight } = document.documentElement;
    menu.style.setProperty("--opener-size", `${opener.right - opener.left}px`);
    const height = menu.offsetHeight;
    const isAbove = opener.bottom + GAP_PX + height > clientHeight - EDGE_PX && opener.top - GAP_PX - height >= EDGE_PX;
    menu.classList.toggle("is-above", isAbove);
    placeAtOpener(menu);
}

/** Puts a popover menu at what opened it, on the side of it where the menu stands, moved the least that puts all of it in the window; nothing for a sheet on a phone. */
function placeAtOpener(menu) {
    if (menu.hasAttribute(PHONE_SHEET) && isPhone())
        return;

    const opener = menu.parentElement.getBoundingClientRect();
    const { clientWidth, clientHeight } = document.documentElement;
    const isAbove = menu.classList.contains("is-above");
    const isRightToLeft = getComputedStyle(menu).direction === "rtl";
    menu.style[isRightToLeft ? "right" : "left"] = `${isRightToLeft ? clientWidth - opener.right : opener.left}px`;
    menu.style[isAbove ? "bottom" : "top"] = isAbove ? `${clientHeight - opener.top + GAP_PX}px` : `${opener.bottom + GAP_PX}px`;
    keepInWindow(menu);
}

/** Keeps a popover menu whose size changed at what opened it and in the window, without moving what the pointer is on: until it leaves, the menu scrolls instead. */
function takeSize(menu) {
    if (!menu.matches(":hover")) {
        placeAtOpener(menu);
        return;
    }

    const { clientWidth, clientHeight } = document.documentElement;
    if (menu.style.top)
        menu.style.maxHeight = `${clientHeight - parseFloat(menu.style.top) - EDGE_PX}px`;

    const room = clientWidth - parseFloat(menu.style.left || menu.style.right) - EDGE_PX;
    if (menu.offsetWidth > room)
        menu.style.maxWidth = `${room}px`;
}

/** Moves a popover menu the least that puts all of it in the window. */
function keepInWindow(menu) {
    Object.assign(menu.style, { maxWidth: "", maxHeight: "" });
    const { clientWidth, clientHeight } = document.documentElement;
    keepOnAxis(menu, menu.style.left ? "left" : "right", clientWidth - menu.offsetWidth);
    keepOnAxis(menu, menu.style.top ? "top" : "bottom", clientHeight - menu.offsetHeight);
}

/** Moves a popover menu the least along the side it is placed from, which leaves this many pixels of the window free; nothing for a menu its styles place. */
function keepOnAxis(menu, side, free) {
    const place = parseFloat(menu.style[side]);
    if (!Number.isNaN(place))
        menu.style[side] = `${Math.max(EDGE_PX, Math.min(place, free - EDGE_PX))}px`;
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
 * names at its top, or as many pixels as its data-opens-at says past its left edge. An element opened at its top stays there
 * while those beside it change their height, until the person presses, scrolls or types.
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
            stayAt(item);
        else
            element.scrollTo({ left: Number(opensAt) });
    }

    function stayAt(item) {
        const heights = new ResizeObserver(scroll);
        const acting = new AbortController();
        let settled;
        for (const child of element.children)
            heights.observe(child);

        for (const act of ACTS)
            document.addEventListener(act, stop, { capture: true, passive: true, signal: acting.signal });

        element.addEventListener("scroll", stopWhenMoved, { passive: true, signal: acting.signal });
        scroll();

        function scroll() {
            if (!item.isConnected) {
                stop();
                return;
            }

            element.scrollTo({ top: startOf(firstInSight(item)) });
            settled = { top: element.scrollTop, height: element.scrollHeight };
        }

        /** Stops when a screen reader or a search of the page scrolled, not the browser making up for a changed height. */
        function stopWhenMoved() {
            if (element.scrollHeight === settled.height && Math.abs(element.scrollTop - settled.top) > 1)
                stop();
        }

        function stop() {
            heights.disconnect();
            acting.abort();
        }
    }

    function startOf(child) {
        return element.scrollTop + child.getBoundingClientRect().top - element.getBoundingClientRect().top - element.clientTop;
    }

    /* The item, or near the end the nearest one before it that the element can scroll to the top. */
    function firstInSight(item) {
        let first = item;
        while (first.previousElementSibling && startOf(first) > element.scrollHeight - element.clientHeight)
            first = first.previousElementSibling;

        return first;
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

/** Puts the caret or marked text of the field being written in back once the dialog closes and focus returns there. */
function keepCaret(dialog) {
    dialog.addEventListener("close", holdCaret(), { once: true });
}

/** Notes the caret or marked text of the field being written in, which focus returning there moves to the start; the returned function puts it back while the field has the focus. */
export function holdCaret() {
    const field = document.activeElement;
    const { selectionStart, selectionEnd, selectionDirection } = field;
    const { anchorNode, anchorOffset, focusNode, focusOffset } = getSelection();
    return () => {
        if (document.activeElement !== field)
            return;

        if (typeof selectionStart === "number")
            field.setSelectionRange(selectionStart, selectionEnd, selectionDirection);
        else if (field.isContentEditable && field.contains(anchorNode) && field.contains(focusNode))
            getSelection().setBaseAndExtent(anchorNode, anchorOffset, focusNode, focusOffset);
    };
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

/** Scrolls what holds the element with this id, and nothing around that, until the element is at its top, and moves focus to it. */
export function goTo(elementId) {
    const element = document.getElementById(elementId);
    if (!element)
        return;

    element.tabIndex = -1;
    element.focus({ preventScroll: true });
    let box = element.parentElement;
    while (box && !(box.scrollHeight > box.clientHeight && /auto|scroll/.test(getComputedStyle(box).overflowY)))
        box = box.parentElement;

    if (!box || box === document.documentElement || box === document.body) {
        scrollIntoView(elementId);
        return;
    }

    const behavior = matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
    const margin = parseFloat(getComputedStyle(element).scrollMarginBlockStart);
    box.scrollBy({ top: element.getBoundingClientRect().top - box.getBoundingClientRect().top - margin, behavior });
}

/** Moves focus to the first refused answer of the form with this id, or to the refusal itself when it names no answer, and scrolls both into sight; nothing while the person writes elsewhere, or once they have left a form that saves by itself. */
export function goToRefusal(formId) {
    const form = document.getElementById(formId);
    const refusal = form && [...form.querySelectorAll("[data-refusal]")].find(isShown);
    if (!refusal || isElsewhere(form))
        return;

    const answer = refusedAnswer(form, refusal);
    if (!answer)
        refusal.tabIndex = -1;

    (answer ?? refusal).focus({ preventScroll: true });
    for (const part of [refusal, answer]) {
        if (part && !isInSight(part))
            part.scrollIntoView({ block: "center" });
    }
}

/** Moves focus from a refusal of the form with this id to its submit button, or to its first answer when it shows none; nothing while focus is elsewhere. */
export function leaveRefusal(formId) {
    const form = document.getElementById(formId);
    const active = document.activeElement;
    if (!form?.contains(active) || !active.matches("[data-refusal]"))
        return;

    const controls = [...form.querySelectorAll(ANSWERS)].filter(takesFocus);
    (controls.find(control => control.matches("[type='submit']")) ?? controls[0])?.focus({ preventScroll: true });
}

/** Whether the middle of this element is in the window with nothing over it, such as a header that stays in place. */
function isInSight(element) {
    const { left, top, width, height } = element.getBoundingClientRect();
    return element.contains(document.elementFromPoint(left + width / 2, top + height / 2));
}

/** Whether the person has gone on from this form: to another place to write in, or out of a form that saves as they leave it. */
function isElsewhere(form) {
    const active = document.activeElement;
    if (form.contains(active))
        return false;

    return form.classList.contains("autosave") || Boolean(active) && (active.isContentEditable || active.matches("input, select, textarea"));
}

/** The control whose answer this refusal is about: the one it describes, the one it is named after, or the one just before it, and of several the first left empty; undefined when it is about no single answer. */
function refusedAnswer(form, refusal) {
    if (!refusal.id)
        return undefined;

    const named = form.querySelector(`[aria-describedby~="${CSS.escape(refusal.id)}"]`) ?? document.getElementById(refusal.id.replace(/-refusal$/, ""));
    const within = named ? [named, ...named.querySelectorAll(ANSWERS)].filter(takesFocus) : [];
    const written = refusal.closest(".editor-field")?.querySelector("[contenteditable='true']");
    const entries = within.filter(control => !control.matches("button"));
    return entries.find(control => control.value === "") ?? entries[0] ?? within[0] ?? written
        ?? [...form.querySelectorAll(ANSWERS)].filter(control => takesFocus(control) && control.compareDocumentPosition(refusal) & Node.DOCUMENT_POSITION_FOLLOWING).at(-1);
}

function takesFocus(control) {
    return control.matches(ANSWERS) && !control.disabled && isShown(control);
}

function isShown(element) {
    return element.checkVisibility({ visibilityProperty: true });
}

/** Resolves to whether any of the element with this id came in sight: false when there is none, or once it is taken away. */
export function whenInSight(elementId) {
    const element = document.getElementById(elementId);
    if (!element)
        return Promise.resolve(false);

    return new Promise(resolve => {
        const watching = new IntersectionObserver(entries => {
            const isInSight = entries.at(-1).isIntersecting;
            if (!isInSight && element.isConnected)
                return;

            watching.disconnect();
            resolve(isInSight);
        });
        watching.observe(element);
    });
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

/** How far below the foot of a box an element in it counts as near. */
const NEAR_PX = 400;

/** Tells the listener each time the box with this id is scrolled near the element that its data-more names, while there is one, until the returned handle's remove is called. */
export function watchMore(boxId, listener) {
    const box = document.getElementById(boxId);
    if (!box)
        return null;

    let isTelling = false;

    async function tellIfNear() {
        const element = document.getElementById(box.dataset.more);
        if (isTelling || !element || element.getBoundingClientRect().top > box.getBoundingClientRect().bottom + NEAR_PX)
            return;

        isTelling = true;
        try {
            await listener.invokeMethodAsync("NearedAsync");
        } finally {
            isTelling = false;
        }
    }

    function remove() {
        box.removeEventListener("scroll", tellIfNear);
    }

    box.addEventListener("scroll", tellIfNear, { passive: true });
    return { remove };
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
