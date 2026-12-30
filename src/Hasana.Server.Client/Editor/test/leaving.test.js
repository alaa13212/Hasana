import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { startEditing } from "../../wwwroot/js/editing.js";
import { TextBox } from "./textBox.js";

globalThis.MutationObserver = class {
    disconnect() {}

    observe() {}
};

class FakeElement extends TextBox {
    parts = [];

    closest() {
        return null;
    }

    contains(other) {
        return other === this || this.parts.includes(other);
    }
}

const body = {};

beforeEach(() => {
    globalThis.document = { hasFocus: () => true, getElementById: () => null, activeElement: body };
    globalThis.window = new EventTarget();
});

/** A text box that is being written in, in its field, with what the page is told. */
function write(settings = { isLeftByKeys: true }) {
    const field = new FakeElement();
    const box = Object.assign(new FakeElement(), { closest: () => field });
    const textArea = Object.assign(new FakeElement(), { parentElement: box, value: "", closest: selector => selector === ".editor-field" ? field : null });
    const tool = {};
    field.parts = [box, textArea, tool];
    textArea.blur = () => leave(null);
    const told = [];
    const editing = startEditing(textArea, settings, { invokeMethodAsync: name => told.push(name) });
    document.activeElement = textArea;
    return { editing, leave, press, told, tool };

    function leave(relatedTarget, landsOn = relatedTarget ?? body) {
        document.activeElement = landsOn;
        field.dispatchEvent(Object.assign(new Event("focusout"), { relatedTarget }));
    }

    function press(key, more = {}) {
        const event = Object.assign(new Event("keydown", { cancelable: true }), { key }, more);
        box.dispatchEvent(event);
        return event;
    }
}

/** Waits for what the editor does once focus has settled. */
const settle = () => new Promise(resolve => setTimeout(resolve, 5));

const elsewhere = { closest: () => null };

test("focus that goes elsewhere in the page leaves the text", async () => {
    const { leave, told } = write();

    leave(elsewhere);
    await settle();

    assert.deepEqual(told, ["LeftAsync"]);
});

test("focus on the bar, in a dialog that gives it back or in another window leaves nothing", async () => {
    const { leave, told, tool } = write();

    leave(tool);
    leave({ closest: () => ({}) });
    document.hasFocus = () => false;
    leave(null);
    document.hasFocus = () => true;
    leave(null, tool);
    await settle();

    assert.deepEqual(told, []);
});

for (const [name, key, more] of [["Escape", "Escape", {}], ["Ctrl+Enter", "Enter", { ctrlKey: true }], ["Cmd+Enter", "Enter", { metaKey: true }]]) {
    test(`${name} leaves the text and goes no further`, async () => {
        const { press, told } = write();

        const event = press(key, more);
        await settle();

        assert.equal(event.defaultPrevented, true);
        assert.deepEqual(told, ["LeftAsync"]);
    });
}

test("Enter alone and keys while a word is composed stay in the text", async () => {
    const { press, told } = write();

    press("Enter");
    press("Escape", { isComposing: true });
    await settle();

    assert.deepEqual(told, []);
});

test("a text that is not left by keys hears nothing of leaving", async () => {
    const { leave, press, told } = write({});

    press("Escape");
    leave(elsewhere);
    await settle();

    assert.deepEqual(told, []);
});

test("an editor taken off the page tells nothing more", async () => {
    const { editing, leave, told } = write();

    leave(elsewhere);
    editing.remove();
    await settle();

    assert.deepEqual(told, []);
});
