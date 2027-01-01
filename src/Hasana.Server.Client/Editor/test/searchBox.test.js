import assert from "node:assert/strict";
import { test } from "node:test";
import { attach } from "../../wwwroot/js/searchBox.js";
import { listen } from "../../wwwroot/js/shortcuts.js";

const COVERS = "dialog[open], [popover]:popover-open";
const COMPLETE = { shortcut: "complete", key: "Enter", isWithControl: true, isWithShift: false, after: null, reach: 6 };

/** A text input of the page, which takes the caret to its start when it gets the focus, as browsers may. */
class Field extends EventTarget {
    isConnected = true;
    isContentEditable = false;
    type = "text";
    selectionStart = 0;
    selectionEnd = 0;
    selectionDirection = "none";

    focus() {
        const relatedTarget = document.activeElement;
        if (relatedTarget === this)
            return;

        document.activeElement = this;
        this.setSelectionRange(0, 0, "none");
        this.dispatchEvent(Object.assign(new Event("focus"), { relatedTarget }));
    }

    blur() {
        document.activeElement = document.body;
    }

    setSelectionRange(start, end, direction) {
        Object.assign(this, { selectionStart: start, selectionEnd: end, selectionDirection: direction });
    }

    hasAttribute() {
        return false;
    }

    matches(selector) {
        return selector === "input";
    }

    closest() {
        return null;
    }
}

/** A page with a field of its own and the search box, where something covers the page or nothing does. */
function pageWithBox(isCovered = false) {
    const body = new EventTarget();
    globalThis.document = { body, activeElement: body, querySelector: selector => isCovered && selector === COVERS ? {} : null, querySelectorAll: () => [] };
    globalThis.getSelection = () => ({ anchorNode: null, anchorOffset: 0, focusNode: null, focusOffset: 0 });
    const field = new Field();
    const box = Object.assign(new EventTarget(), {
        open: false,
        contains: element => element === box || element === field,
        setAttribute: () => {},
        removeAttribute: () => {},
        showModal: () => box.open = true,
        close: () => box.open = false,
    });
    return { box, field, name: new Field(), handle: attach(box, field) };
}

function caretOf({ selectionStart, selectionEnd }) {
    return [selectionStart, selectionEnd];
}

test("leaving gives the focus and the caret back to the field of the page being written in", () => {
    const { field, name, handle } = pageWithBox();
    name.focus();
    name.setSelectionRange(2, 5, "forward");

    handle.enter(false);
    assert.equal(document.activeElement, field);
    handle.leave();

    assert.equal(document.activeElement, name);
    assert.deepEqual(caretOf(name), [2, 5]);
});

test("leaving the list opened from the words of the search page puts the caret back in them, not in what had the focus before", () => {
    const { field, name, handle } = pageWithBox();
    name.focus();
    field.focus();
    field.setSelectionRange(3, 3, "none");

    handle.enter(true);
    field.setSelectionRange(0, 0, "none");
    handle.leave();

    assert.equal(document.activeElement, field);
    assert.deepEqual(caretOf(field), [3, 3]);
});

test("leaving the list opened on the search page from elsewhere gives the focus back there", () => {
    const { name, handle } = pageWithBox();
    name.focus();

    handle.enter(true);
    handle.leave();

    assert.equal(document.activeElement, name);
});

test("leaving keeps the focus where the person moved it", () => {
    const { name, handle } = pageWithBox();
    const other = new Field();
    name.focus();

    handle.enter(false);
    other.focus();
    handle.leave();

    assert.equal(document.activeElement, other);
});

test("the box opens as a dialog only over what covers the page, and is back in the page once left", () => {
    for (const isCovered of [true, false]) {
        const { box, handle } = pageWithBox(isCovered);

        handle.enter(false);
        assert.equal(box.open, isCovered);
        handle.leave();

        assert.equal(box.open, false);
    }
});

test("Ctrl+Enter in the box is kept from the browser and does not reach the Shortcuts of the page, as it does from elsewhere", () => {
    assert.deepEqual(pressCtrlEnterIn(({ field }) => field), { run: [], isKept: true });
    assert.deepEqual(pressCtrlEnterIn(() => Object.assign(new Field(), { matches: () => false })).run, ["complete"]);
});

/** Presses Ctrl+Enter in an element of a page that shows a task: the Shortcuts it runs, and whether the element itself keeps the key from the browser. */
function pressCtrlEnterIn(pick) {
    const run = [];
    const target = pick(pageWithBox());
    globalThis.window = new EventTarget();
    document.querySelector = selector => selector.startsWith("#task-pane") ? {} : null;
    Object.defineProperty(globalThis, "navigator", { value: { platform: "Win32" }, configurable: true });
    listen([COMPLETE], { invokeMethodAsync: async (_, shortcut) => run.push(shortcut) });
    const event = Object.assign(new Event("keydown", { cancelable: true }), { key: "Enter", code: "Enter", ctrlKey: true, shiftKey: false, altKey: false, metaKey: false, repeat: false });
    target.dispatchEvent(event);
    const isKept = event.defaultPrevented;
    Object.defineProperty(event, "target", { value: target });
    window.dispatchEvent(event);
    return { run, isKept };
}
