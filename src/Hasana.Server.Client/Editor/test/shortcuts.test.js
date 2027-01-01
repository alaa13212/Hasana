import assert from "node:assert/strict";
import { test } from "node:test";
import { listen } from "../../wwwroot/js/shortcuts.js";

const SELECTED = "[data-selected]";
const TASK = `#task-pane, [data-highlighted], ${SELECTED}`;
const OPEN_TASK = `#task-pane, ${SELECTED}`;
const DIALOG = "dialog[open], [role=dialog]";
const COMPLETE = { shortcut: "complete", key: "Enter", isWithControl: true, isWithShift: false, after: null, reach: 6 };
const FOLLOW = { shortcut: "follow", key: "f", isWithControl: false, isWithShift: false, isPlainCharacter: true, after: null, reach: 6 };
const FILTER = { ...FOLLOW, shortcut: "filter", reach: 9 };
const SECTION = { shortcut: "section", key: "n", isWithControl: false, isWithShift: false, isPlainCharacter: true, after: null, reach: 7 };
const ARCHIVE = { shortcut: "archive", key: "e", isWithControl: false, isWithShift: false, isPlainCharacter: true, after: null, reach: 8 };

/** An element that stands inside whatever answers to these selectors, and is itself a text input when it takes typing. */
function elementIn(selectors, isTyped = false) {
    return {
        isContentEditable: false,
        type: "text",
        matches: selector => isTyped && selector === "input",
        closest: selector => selectors.includes(selector) ? {} : null,
    };
}

/** The Shortcuts run by one press on a page that shows what these selectors find. */
function press(shown, key, target = elementIn([]), onRun = () => {}) {
    const run = [];
    globalThis.window = new EventTarget();
    globalThis.document = { querySelector: selector => shown.includes(selector) ? {} : null, querySelectorAll: () => [] };
    Object.defineProperty(globalThis, "navigator", { value: { platform: "Win32" }, configurable: true });
    listen([COMPLETE, FOLLOW, FILTER, SECTION, ARCHIVE], {
        invokeMethodAsync: async (_, shortcut, isInPaneField) => {
            run.push(shortcut);
            onRun(shortcut, isInPaneField);
        },
    });
    const event = new Event("keydown", { cancelable: true });
    Object.defineProperty(event, "target", { value: target });
    window.dispatchEvent(Object.assign(event, { code: "", ctrlKey: false, shiftKey: false, altKey: false, metaKey: false, repeat: false, ...key }));
    return run;
}

test("a letter acts on an open task or highlighted row, and N only on an open task", () => {
    assert.deepEqual(press([TASK], { key: "f" }), ["follow"]);
    assert.deepEqual(press([], { key: "f" }), []);
    assert.deepEqual(press([TASK], { key: "n" }), []);
    assert.deepEqual(press([TASK, OPEN_TASK], { key: "n" }), ["section"]);
});

test("the keys of a task are heard while tasks are selected, N included, with no row highlighted and no task open", () => {
    for (const [key, shortcut] of [[{ key: "f" }, "follow"], [{ key: "n" }, "section"], [{ key: "Enter", ctrlKey: true }, "complete"]])
        assert.deepEqual(press([TASK, OPEN_TASK, SELECTED], key), [shortcut]);
});

test("F follows the task in reach, and opens the Filter menu where there is none", () => {
    assert.deepEqual(press(["#filter-button"], { key: "f" }), ["filter"]);
    assert.deepEqual(press([TASK, "#filter-button"], { key: "f" }), ["follow"]);
    assert.deepEqual(press(["#filter-button", DIALOG], { key: "f" }), []);
});

test("the letters of the Inbox act only where its items are listed", () => {
    assert.deepEqual(press([TASK], { key: "e" }), []);
    assert.deepEqual(press(["[data-shortcut-rows][data-inbox]"], { key: "e" }), ["archive"]);
});

test("a key held down acts once", () => {
    assert.deepEqual(press([TASK], { key: "f", repeat: true }), []);
    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true, repeat: true }), []);
});

test("neither letters nor Ctrl+Enter act while a dialog, such as the Attachment viewer, is open", () => {
    assert.deepEqual(press([TASK, DIALOG], { key: "f" }), []);
    assert.deepEqual(press([TASK, DIALOG], { key: "Enter", ctrlKey: true }), []);
});

test("Ctrl+Enter completes the task from a field of the pane, where letters are typed", () => {
    const name = elementIn(["#task-pane"], true);

    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true }, name), ["complete"]);
    assert.deepEqual(press([TASK], { key: "f" }, name), []);
});

test("Ctrl+Enter completes the task from a text box of an answer, such as a verdict's comment", () => {
    const verdict = elementIn(["#task-pane", ".editor-field, form:not(.autosave) textarea", "textarea, select"], true);

    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true }, verdict), ["complete"]);
    assert.deepEqual(press([TASK, DIALOG], { key: "Enter", ctrlKey: true }, verdict), []);
});

test("Ctrl+Enter leaves the task alone in the comment and the description, and in text boxes outside the pane", () => {
    const own = elementIn(["#task-pane", "#comment-form, #task-description-section .editor-field"], true);

    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true }, own), []);
    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true }, elementIn([], true)), []);
});

test("Ctrl+Enter tells whether it was typed in a field of the pane, where it is for the open task alone", () => {
    const told = [];
    const complete = { key: "Enter", ctrlKey: true };
    for (const target of [elementIn(["#task-pane"], true), elementIn(["#task-pane"]), elementIn([])])
        press([TASK, SELECTED], complete, target, (_, isInPaneField) => told.push(isInPaneField));

    assert.deepEqual(told, [true, false, false]);
});

test("Ctrl+Enter acts though a link or button has focus", () => {
    const link = elementIn(["a, button, input, summary, [tabindex='0']"]);

    assert.deepEqual(press([TASK], { key: "Enter", ctrlKey: true }, link), ["complete"]);
});

test("Escape pressed outside an open date picker is passed to the picker, and closes other menus by their backdrop", () => {
    assert.deepEqual(escapeOutside("[data-closes-on-escape]"), ["Escape"]);
    assert.deepEqual(escapeOutside(null), ["backdrop"]);
});

/** What Escape does to an open menu that answers to this selector: the key it is passed, or the click on its backdrop. */
function escapeOutside(selector) {
    const done = [];
    globalThis.KeyboardEvent = class extends Event {
        constructor(type, { key, ...init }) {
            super(type, init);
            this.key = key;
        }
    };
    const menu = { matches: each => each === selector, contains: () => false, dispatchEvent: event => done.push(event.key) };
    const backdrop = { parentElement: { contains: () => false }, nextElementSibling: menu, click: () => done.push("backdrop") };
    globalThis.window = new EventTarget();
    globalThis.document = { querySelector: () => null, querySelectorAll: each => each === "[data-menu-backdrop]" ? [backdrop] : [] };
    listen([], { invokeMethodAsync: async () => {} });
    const event = new Event("keydown", { cancelable: true });
    Object.defineProperty(event, "target", { value: elementIn([]) });
    window.dispatchEvent(Object.assign(event, { key: "Escape", code: "Escape", ctrlKey: false, shiftKey: false, altKey: false, metaKey: false, repeat: false }));
    return done;
}
