const ROWS = "[data-shortcut-rows]";
const COLUMNS = "[data-shortcut-rows=columns]";
const HIGHLIGHTED = "data-highlighted";

/** The name of a row, which opens it, and what does so in a row without one. */
const ROW_NAME = ".row-link, .task-name, .card-link";
const ROW_OPENER = "a[href], button";

/** What must be on the page for a key to do anything, in the order of ShortcutReach. */
const REACHES = ["body", ROWS, COLUMNS, `[${HIGHLIGHTED}]`];

const DIALOG = "dialog[open], [role=dialog]";
const MENU_BACKDROP = "[data-menu-backdrop]";
const PANE_CLOSE = "[data-pane-close]";
const PANE = ".task-pane";

/** What takes no text though it is an input. */
const NOT_TYPED = ["button", "checkbox", "color", "file", "image", "radio", "range", "reset", "submit"];

/** What the arrow keys already move through or change. */
const ARROWED = "[data-drag-handle], [role=separator], [role=slider], [role=listbox], [role=menu], [role=grid], [role=radiogroup], [role=tablist], input[type=radio], input[type=range], audio, video";

/** What Enter already presses. */
const PRESSED = "a, button, input, summary, [tabindex='0']";

const MODIFIERS = ["Shift", "Control", "Alt", "Meta", "CapsLock"];

/** How long after the first key of two the second still counts. */
const SEQUENCE_MS = 1500;

/** Whether the keyboard is a Mac's, where Cmd stands for Ctrl. */
export function isMac() {
    return /mac|iphone|ipad/i.test(navigator.userAgentData?.platform || navigator.platform);
}

/** Marks the row with this id as the highlighted one, and no other; when it is reached, it is also scrolled into view and its name gets focus. */
export function highlight(elementId, isReached) {
    const row = elementId === null ? null : document.getElementById(elementId);
    for (const other of document.querySelectorAll(`[${HIGHLIGHTED}]`)) {
        if (other !== row)
            other.removeAttribute(HIGHLIGHTED);
    }

    if (!row)
        return;

    row.setAttribute(HIGHLIGHTED, "");
    if (!isReached)
        return;

    row.scrollIntoView({ block: "nearest", inline: "nearest" });
    nameOf(row)?.focus({ preventScroll: true });
}

/**
 * Tells the receiver of each Shortcut whose key is pressed where it may act, and has Escape close what is on top: a menu, then a dialog,
 * then the pane. The returned handle turns the letters on or off and stops listening.
 */
export function listen(keys, receiver) {
    const removal = new AbortController();
    const hasCommand = isMac();
    let areLettersOn = true;
    let first = null;
    let isEscapeSpent = false;
    let running = 0;

    const on = (type, handle, isCaptured) => window.addEventListener(type, handle, { capture: isCaptured, signal: removal.signal });
    on("pointerdown", () => first = null, true);
    on("keydown", event => {
        isEscapeSpent = event.key === "Escape" && closeMenu(event);
    }, true);
    on("keydown", event => {
        if (!event.key || event.defaultPrevented || isEscapeSpent || event.isComposing || MODIFIERS.includes(event.key))
            return;

        if (event.key === "Escape")
            closePane(event);
        else
            press(event);
    }, false);

    function press(event) {
        const stroke = strokeOf(event, hasCommand);
        const before = first && event.timeStamp - first.at < SEQUENCE_MS ? first.key : null;
        first = null;
        const found = stroke && keys.find(key => key.after === before && isStroke(key, stroke));
        if (found) {
            if (!mayAct(found, event))
                return;

            event.preventDefault();
            if (!event.repeat || running === 0)
                run(found.shortcut);

            return;
        }

        const opens = stroke && !before && keys.find(key => key.after && isStroke({ ...key, key: key.after }, stroke));
        if (opens && mayAct(opens, event))
            first = { key: stroke.key, at: event.timeStamp };
    }

    async function run(shortcut) {
        running++;
        try {
            await receiver.invokeMethodAsync("PressedAsync", shortcut);
        } finally {
            running--;
        }
    }

    function mayAct(key, event) {
        const { target } = event;
        if ((key.isLetter && !areLettersOn) || !document.querySelector(REACHES[key.reach]) || (event.repeat && key.reach === 0))
            return false;

        if (document.querySelector(DIALOG))
            return false;

        const isSpare = key.isWithControl && key.reach === 0;
        if (!isSpare && (isTyping(target) || document.querySelector(MENU_BACKDROP)))
            return false;

        if (key.key.startsWith("Arrow"))
            return !target.closest?.(ARROWED);

        const pressed = key.key === "Enter" && target.closest?.(PRESSED);
        return !pressed || pressed === nameOf(document.querySelector(`[${HIGHLIGHTED}]`));
    }

    return {
        turnLetters(areOn) {
            areLettersOn = areOn;
        },
        remove() {
            removal.abort();
        }
    };
}

function nameOf(row) {
    return row?.querySelector(ROW_NAME) ?? row?.querySelector(ROW_OPENER);
}

function isStroke(key, stroke) {
    return key.key === stroke.key && key.isWithControl === stroke.isWithControl;
}

/** The key pressed as an English keyboard names it, and whether Ctrl, or Cmd on a Mac, was held; null for one held with other keys. */
function strokeOf(event, hasCommand) {
    const isWithControl = hasCommand ? event.metaKey : event.ctrlKey;
    if (event.altKey || (hasCommand ? event.ctrlKey : event.metaKey))
        return null;

    const key = isLatin(event.key) ? event.key : physicalKey(event);
    const isSign = key === "/" || key === "?";
    return event.shiftKey && !isSign ? null : { key: key.length === 1 ? key.toLowerCase() : key, isWithControl };
}

/** Whether the layout typed something an English one could; the keys it has names for count too. */
function isLatin(key) {
    return /^[\x20-\x7e]+$/.test(key);
}

/** What the same key types on an English keyboard. */
function physicalKey({ code, shiftKey }) {
    if (code === "Slash")
        return shiftKey ? "?" : "/";

    return code.startsWith("Key") ? code.slice("Key".length) : code;
}

function isTyping(target) {
    return target.isContentEditable || !!target.closest?.("textarea, select") || (target.matches?.("input") && !NOT_TYPED.includes(target.type));
}

/**
 * Closes the menu on top when Escape is pressed outside its content, and otherwise leaves it to the menu, keeping any dialog it stands in open.
 * Returns whether there was one.
 */
function closeMenu(event) {
    const { target } = event;
    const dialogs = [...document.querySelectorAll("dialog[open]")];
    const layer = target.closest?.("dialog[open]") ?? dialogs.at(-1) ?? document;
    const backdrops = [...layer.querySelectorAll(MENU_BACKDROP)];
    const backdrop = backdrops.findLast(each => each.parentElement.contains(target)) ?? backdrops.at(-1);
    if (!backdrop)
        return false;

    event.preventDefault();
    if (backdrop.nextElementSibling?.contains(target))
        return true;

    event.stopImmediatePropagation();
    backdrop.click();
    return true;
}

/** Closes the pane as its button does, after what is being typed in it has saved; text typed elsewhere, and a list open under its box, keep Escape. */
function closePane(event) {
    const { target } = event;
    if (document.querySelector(DIALOG) || target.closest?.("[role=combobox][aria-expanded=true]"))
        return;

    const close = [...document.querySelectorAll(PANE_CLOSE)].at(-1);
    if (!close || (isTyping(target) && !target.closest(PANE)))
        return;

    event.preventDefault();
    if (isTyping(target))
        target.blur();

    close.click();
}
