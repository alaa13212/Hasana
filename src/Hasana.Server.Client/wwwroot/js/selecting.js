import { HANDLE } from "./gestures.js";
import { isNarrow } from "./page.js";
import { isMac, isTyping, ROW_NAME } from "./shortcuts.js";

const SELECTED = "data-selected";
const TOUCH = "touch";

/** What a click acts on itself inside a row, or in what a row opens over the page. */
const OWN_CLICK = "a, button, input, select, textarea, label, summary, audio, video, [role=button], [contenteditable], [data-drag-handle], .dropdown-content, [popover], dialog";

/** Where a right click opens the browser's own menu, inside a row or in what a row opens over the page. */
const OWN_MENU = "a, input, textarea, select, audio, video, [contenteditable], .dropdown-content, [popover], dialog";

/** What a right click lands on beside the open menu of a row. */
const ROW_MENU_BACKDROP = ".row-menu > [data-menu-backdrop]";

/** What opens a task and names its id, and the row around it that opens the same. */
const TASK = "[data-opens-task]";
const LINKED_ROW = ".row-linked";
const AROUND_TASK = `${LINKED_ROW}, .timeline-row`;

/** What surrounds lists whose rows open no task and have a menu all the same, and such a row. */
const ITEM_MENUS = "[data-item-menus]";
const ITEM_ROW = "li[id], tr[id]:not(.is-nested)";

/** What a finger that rests drags once it moves: a card without a handle, whose menu shows when the finger lifts in place. */
const DRAGGED_ITEM = "[data-drop-list] [data-drag-id]";

/** What holds the tasks a finger drags on a wide screen: a Timeline or Calendar view. */
const DATED_VIEW = ".timeline-main";

/** What a finger presses or holds for its own ends inside a row. */
const HELD_ALONE = `.like, ${HANDLE}`;

/** How long a finger rests on a row before its menu shows, and how far it may stray meanwhile. */
const LONG_PRESS_MS = 500;
const LONG_PRESS_STRAY_PX = 10;

/** What finds the row at an element, of each listener on the page. */
const finders = new Set();

/** The finder of the row whose menu was asked for last. */
let lastFinder = null;

/**
 * Tells the receiver of clicks on the marked rows and their names: one with Ctrl, or Cmd on a Mac, toggles a row, one with Shift extends to it, and a
 * plain one is told while rows are selected. It is asked for the menu of a row too. The returned handle marks rows and stops listening.
 */
export function listen(receiver) {
    const removal = new AbortController();
    const hasCommand = isMac();
    let rowIds = new Set();
    let selectedIds = new Set();
    let pointer = null;

    const on = (type, handle) => window.addEventListener(type, handle, { capture: true, signal: removal.signal });
    listenForMenu(on, target => {
        const row = rowOf(target);
        return row && { element: row, ask: place => receiver.invokeMethodAsync("MenuAskedAsync", { elementId: row.id, ...place }) };
    }, removal.signal);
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

/** Tells the receiver which task's menu to show and where, of those that the elements with the given ids hold, until the returned handle's remove is called. */
export function listenForMenus(receiver, withinIds) {
    const removal = new AbortController();
    const on = (type, handle) => window.addEventListener(type, handle, { capture: true, signal: removal.signal });
    listenForMenu(on, target => {
        const opener = target.closest(TASK) ?? target.closest(AROUND_TASK)?.querySelector(TASK);
        const row = target.closest(ITEM_MENUS) ? target.closest(ITEM_ROW) : opener && (opener.closest(`${LINKED_ROW}[id]`) ?? opener.closest("[id]"));
        if (!row || !withinIds.some(id => document.getElementById(id)?.contains(row)))
            return null;

        const taskId = opener ? Number(opener.dataset.opensTask) : null;
        return { element: row, ask: place => receiver.invokeMethodAsync("MenuAskedAsync", { elementId: row.id, taskId, ...place }) };
    }, removal.signal);

    return {
        remove() {
            removal.abort();
        }
    };
}

/** Asks for the menu of the row that find answers for an element, at a right click with the mouse, the menu key or the long press of a finger, until the signal is aborted. */
function listenForMenu(on, find, signal) {
    let pointer = null;
    let held = null;
    let isPressSpent = false;

    const findAsked = target => {
        const row = target && find(target);
        const own = target?.closest(OWN_MENU);
        return row && (!own || !row.element.contains(own) || own.matches(ROW_NAME)) ? row : null;
    };
    const ask = (row, { x, y }) => {
        lastFinder = findAsked;
        row.ask({ left: x, top: y });
    };
    const letGo = () => {
        clearTimeout(held?.timer);
        held = null;
    };
    const askHeld = () => {
        const { row, at } = held;
        letGo();
        isPressSpent = true;
        ask(row, at);
    };

    const rest = () => {
        held.hasRested = true;
        if (!held.isDragged)
            askHeld();
    };

    finders.add(findAsked);
    signal.addEventListener("abort", () => {
        finders.delete(findAsked);
        if (lastFinder === findAsked)
            lastFinder = null;

        letGo();
    });

    on("pointerdown", event => {
        pointer = event.pointerType;
        isPressSpent = false;
        letGo();
        const row = pointer === TOUCH && event.isPrimary && !isHeldForItself(event.target) ? findAsked(event.target) : null;
        if (row)
            held = { row, at: { x: event.clientX, y: event.clientY }, timer: setTimeout(rest, LONG_PRESS_MS), isDragged: isDragged(event.target), hasRested: false };
    });
    on("pointermove", event => {
        if (held && Math.hypot(event.clientX - held.at.x, event.clientY - held.at.y) > LONG_PRESS_STRAY_PX)
            letGo();
    });
    on("pointerup", () => held?.hasRested ? askHeld() : letGo());
    on("pointercancel", letGo);
    on("scroll", letGo);
    on("click", event => {
        if (!isPressSpent)
            return;

        isPressSpent = false;
        event.preventDefault();
        event.stopImmediatePropagation();
    });

    on("contextmenu", event => {
        if ((event.pointerType || pointer) === TOUCH) {
            if (!held && !isPressSpent)
                return;

            event.preventDefault();
            if (held)
                rest();

            return;
        }

        if (event.shiftKey)
            return;

        const backdrop = event.target.closest(ROW_MENU_BACKDROP);
        const target = backdrop ? document.elementsFromPoint(event.clientX, event.clientY).find(element => element !== backdrop) : event.target;
        const row = findAsked(target);
        if (!row && (!backdrop || [...finders].some(finder => finder(target))))
            return;

        event.preventDefault();
        event.stopImmediatePropagation();
        if (backdrop && (!row || (lastFinder && lastFinder !== findAsked)))
            backdrop.click();

        if (row)
            ask(row, { x: event.clientX, y: event.clientY });
    });
}

/** Whether a finger that rests on the element and then moves drags a card. */
function isDragged(element) {
    const item = element.closest(DRAGGED_ITEM);
    return item !== null && !item.querySelector(HANDLE);
}

/** Whether a finger that rests on the element drags it at once or does something of its own. */
function isHeldForItself(element) {
    return element.closest(HELD_ALONE) !== null || (element.closest(DATED_VIEW) !== null && !isNarrow());
}
