import assert from "node:assert/strict";
import { test } from "node:test";

let press;
globalThis.document = { body: { addEventListener: (_, listener) => press = listener } };
await import("../../wwwroot/js/elements.js");

/** What happens when keys are pressed in an element, which a dialog's text box is or is not. */
function pressIn({ isDialogText = true, ...keys }) {
    const done = [];
    press({
        key: "Enter",
        ...keys,
        target: { matches: () => isDialogText, dispatchEvent: event => done.push(event.type), form: { requestSubmit: () => done.push("submit") } },
        preventDefault: () => done.push("prevent"),
        stopPropagation: () => done.push("stop")
    });
    return done;
}

test("Ctrl+Enter or Cmd+Enter in a dialog's text box tells what was typed, then sends the form", () => {
    assert.deepEqual(pressIn({ ctrlKey: true }), ["prevent", "stop", "change", "submit"]);
    assert.deepEqual(pressIn({ metaKey: true }), ["prevent", "stop", "change", "submit"]);
});

test("Enter alone, a word being composed and a box outside a dialog are left alone", () => {
    assert.deepEqual(pressIn({}), []);
    assert.deepEqual(pressIn({ ctrlKey: true, isComposing: true }), []);
    assert.deepEqual(pressIn({ ctrlKey: true, isDialogText: false }), []);
});
