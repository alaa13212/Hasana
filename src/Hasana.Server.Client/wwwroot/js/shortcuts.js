const ROWS = "[data-shortcut-rows]";
const COLUMNS = "[data-shortcut-rows=columns]";
const SELECTABLE = "[data-shortcut-rows][data-selectable]";
const SELECTION = "[data-selected]";
const HIGHLIGHTED = "data-highlighted";
const OPEN_TASK = "#task-pane";
const INBOX_ITEMS = "[data-shortcut-rows][data-inbox]";
const FILTER = "#filter-button";

/** The name of a row, which opens it, and what does so in a row without one. */
export const ROW_NAME = ".row-link, .task-name, .card-link";
const ROW_OPENER = "a[href], button";

const ANYWHERE = "body";

/** What must be on the page for a key to do anything, in the order of ShortcutReach. */
const REACHES = [ANYWHERE, ROWS, COLUMNS, `[${HIGHLIGHTED}]`, SELECTABLE, SELECTION, `${OPEN_TASK}, [${HIGHLIGHTED}], ${SELECTION}`, `${OPEN_TASK}, ${SELECTION}`, INBOX_ITEMS, FILTER];

/** Where in REACHES a key held down goes on: rows it moves through. */
const REPEATED = [ROWS, COLUMNS, `[${HIGHLIGHTED}]`, SELECTABLE, SELECTION];

const DIALOG = "dialog[open], [role=dialog]";
const MENU_BACKDROP = "[data-menu-backdrop]";

/** A menu the browser opens over the page, which closes on Escape by itself, unlike one with a backdrop of its own. */
const POPOVER = "[popover]:popover-open:not([data-phone-sheet], [data-menu-backdrop])";

/** A list or box open in the page itself, which closes on Escape pressed in it. */
const OPEN_LIST = "[data-closes-on-escape]";

const PANE_CLOSE = "[data-pane-close]";
const PANE = ".task-pane";

/** Where in the pane Ctrl+Enter is for the text being written: the comment, which it posts, and the description. */
const OWN_ENTER = "#comment-form, #task-description-section .editor-field";

/** What takes no text though it is an input. */
const NOT_TYPED = ["button", "checkbox", "color", "file", "image", "radio", "range", "reset", "submit"];

/** What the arrow keys already move through or change. */
const ARROWED = "[data-drag-handle], [role=separator], [role=slider], [role=listbox], [role=menu], [role=grid], [role=radiogroup], [role=tablist], input[type=radio], input[type=range], audio, video";

/** What Enter already presses. */
const PRESSED = "a, button, input, summary, [tabindex='0']";

const SIGNS = ["/", "?"];
const LATIN_LETTER = /^\p{Script=Latin}$/u;

/** What only a layout without Latin letters types. */
const FOREIGN = /[^\u0000-\u00bf\p{Script=Latin}]/u;

/** What the slash key of an English keyboard types on Cyrillic and Hebrew layouts. */
const FOREIGN_SLASHES = [".", ","];

const MODIFIERS = ["Shift", "Control", "Alt", "Meta", "CapsLock"];

/** How long after the first key of two the second still counts. */
const SEQUENCE_MS = 1500;

const SHIFT = "Shift";

/** How long after one press of Shift the next still makes two. */
const DOUBLE_PRESS_MS = 500;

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
 * Tells the receiver of each Shortcut whose key is pressed where it may act, and whether that was in a field of the pane, and has Escape close what is on top: a menu, then a dialog,
 * then the pane. The returned handle turns the letters on or off and stops listening.
 */
export function listen(keys, receiver) {
    const removal = new AbortController();
    const hasCommand = isMac();
    let areLettersOn = true;
    let first = null;
    let shift = null;
    let paneClose = null;
    let isLatin = null;
    let running = 0;

    const on = (type, handle, isCaptured) => window.addEventListener(type, handle, { capture: isCaptured, signal: removal.signal });
    on("pointerdown", () => first = shift = null, true);
    on("keydown", event => {
        shift = pressShift(event, shift);
        isLatin = isLayoutChanger(event, hasCommand) ? null : isLayoutLatin(event, isLatin);
        paneClose = event.key === "Escape" && !event.isComposing ? takeEscape(event) : null;
    }, true);
    on("keyup", event => {
        const pressed = shift;
        shift = releaseShift(event, shift);
        const found = pressed?.isSecond && !shift && event.timeStamp - pressed.at < DOUBLE_PRESS_MS && keys.find(key => key.after === SHIFT && key.key === SHIFT);
        if (found && mayAct(found, event))
            run(found.shortcut);
    }, true);
    on("blur", event => {
        if (event.target === window)
            isLatin = shift = null;
    }, true);
    on("keydown", event => {
        if (!event.key || event.defaultPrevented || event.isComposing || MODIFIERS.includes(event.key))
            return;

        if (event.key === "Escape")
            closePane(event, paneClose);
        else
            press(event);
    }, false);

    function press(event) {
        const stroke = strokeOf(event, hasCommand, isLatin);
        const before = first && event.timeStamp - first.at < SEQUENCE_MS ? first.key : null;
        first = null;
        const pressed = stroke ? keys.filter(key => key.after === before && isStroke(key, stroke)) : [];
        if (pressed.length > 0) {
            const found = pressed.find(key => mayAct(key, event));
            if (!found)
                return;

            event.preventDefault();
            if (!event.repeat || running === 0)
                run(found.shortcut, isTyping(event.target) && isForTask(found, event.target));

            return;
        }

        const opens = stroke && !before && keys.find(key => key.after && isStroke({ ...key, key: key.after }, stroke));
        if (opens && mayAct(opens, event))
            first = { key: stroke.key, at: event.timeStamp };
    }

    async function run(shortcut, isInPaneField = false) {
        running++;
        try {
            await receiver.invokeMethodAsync("PressedAsync", shortcut, isInPaneField);
        } finally {
            running--;
        }
    }

    function mayAct(key, event) {
        const { target } = event;
        const reach = REACHES[key.reach];
        if ((key.isPlainCharacter && !areLettersOn) || !document.querySelector(reach) || (event.repeat && !REPEATED.includes(reach)))
            return false;

        if (document.querySelector(DIALOG) && !key.isHeardInDialogs)
            return false;

        const isSpare = key.isHeardInDialogs || (key.isWithControl && reach === ANYWHERE);
        const isTyped = isTyping(target) && !isForTask(key, target);
        if (!isSpare && (isTyped || document.querySelector(`${MENU_BACKDROP}, ${POPOVER}`)))
            return false;

        if (reach === SELECTION)
            return getSelection().isCollapsed;

        if (key.key.startsWith("Arrow"))
            return !target.closest?.(ARROWED);

        const pressed = key.key === "Enter" && !key.isWithControl && target.closest?.(PRESSED);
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

/** Whether the key is Ctrl+Enter pressed in a field of the pane that has no use for it. */
function isForTask(key, target) {
    return key.key === "Enter" && key.isWithControl && !!target.closest(OPEN_TASK) && !target.closest(OWN_ENTER);
}

/** The press of Shift under way after this key went down: the first or second of two, or null when it is another key, held down or held with others. */
function pressShift({ key, repeat, ctrlKey, altKey, metaKey, isComposing, timeStamp }, last) {
    if (key !== SHIFT || repeat || ctrlKey || altKey || metaKey || isComposing || last?.isDown)
        return null;

    return { at: timeStamp, isDown: true, isSecond: last !== null && timeStamp - last.at < DOUBLE_PRESS_MS };
}

/** The press of Shift that still counts after this key went up; null once the second of two is over. */
function releaseShift({ key }, last) {
    if (key !== SHIFT || !last)
        return last;

    return last.isSecond ? null : { ...last, isDown: false };
}

function nameOf(row) {
    return row?.querySelector(ROW_NAME) ?? (row?.matches(ROW_OPENER) ? row : row?.querySelector(ROW_OPENER));
}

function isStroke(key, stroke) {
    return key.key === stroke.key && key.isWithControl === stroke.isWithControl && key.isWithShift === stroke.isWithShift;
}

/** The key pressed as an English keyboard names it, and whether Ctrl, or Cmd on a Mac, and Shift were held; null for one held with other keys. A sign stands for itself, whatever types it. */
function strokeOf(event, hasCommand, isLatin) {
    const isWithControl = hasCommand ? event.metaKey : event.ctrlKey;
    if (event.altKey || (hasCommand ? event.ctrlKey : event.metaKey))
        return null;

    const key = keyOf(event, isLatin);
    return { key: key.length === 1 ? key.toLowerCase() : key, isWithControl, isWithShift: event.shiftKey && !SIGNS.includes(key) };
}

/** Whether the key is one held or pressed to change the layout. */
function isLayoutChanger({ key, ctrlKey }, hasCommand) {
    return key === "Alt" || (key === "Meta" && !hasCommand) || (key === " " && ctrlKey);
}

/** Whether the layout types Latin letters, by what this key typed and by what was known before; null while nothing has told. */
function isLayoutLatin({ key, ctrlKey, metaKey, altKey }, known) {
    if (!key || ctrlKey || metaKey || altKey)
        return known;

    return LATIN_LETTER.test(key) ? true : FOREIGN.test(key) ? false : known;
}

/** The key by what the layout types, or by where it is on a layout that types no Latin letter; a slash or question mark typed counts on every layout. */
function keyOf(event, isLatin) {
    const { key } = event;
    if (FOREIGN.test(key))
        return physicalKey(event);

    if (key.length > 1 || SIGNS.includes(key) || LATIN_LETTER.test(key))
        return key;

    const isForeign = isLatin === null ? FOREIGN_SLASHES.includes(key) : !isLatin;
    return isForeign ? physicalKey(event) : key;
}

/** What the same key types on an English keyboard. */
function physicalKey({ code, shiftKey }) {
    if (code === "Slash")
        return shiftKey ? "?" : "/";

    return code.startsWith("Key") ? code.slice("Key".length) : code;
}

export function isTyping(target) {
    return target.isContentEditable || !!target.closest?.("textarea, select") || (target.matches?.("input") && !NOT_TYPED.includes(target.type));
}

/**
 * Settles what Escape closes while the page still shows what was open when it was pressed: a list or menu, then a dialog, then the pane.
 * Returns the button that closes the pane when that is on top, and null otherwise.
 */
function takeEscape(event) {
    const { target } = event;
    if (event.repeat) {
        event.preventDefault();
        event.stopImmediatePropagation();
        return null;
    }

    if (target.closest?.(OPEN_LIST)) {
        event.preventDefault();
        return null;
    }

    const popover = document.querySelector(POPOVER);
    if ((popover && !popover.querySelector("dialog[open]")) || closeMenu(event))
        return null;

    if (document.querySelector(DIALOG)) {
        event.stopImmediatePropagation();
        return null;
    }

    return isTyping(target) && !target.closest(PANE) ? null : [...document.querySelectorAll(PANE_CLOSE)].at(-1) ?? null;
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
    const menu = backdrop.nextElementSibling;
    if (menu?.matches(OPEN_LIST))
        menu.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    else
        backdrop.click();

    return true;
}

/** Presses the button that closes the pane, if there is one, after what is being typed in the pane has saved. */
function closePane(event, close) {
    if (!close)
        return;

    event.preventDefault();
    if (isTyping(event.target))
        event.target.blur();

    close.click();
}
