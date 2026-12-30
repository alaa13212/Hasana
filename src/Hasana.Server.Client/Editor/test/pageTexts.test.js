import assert from "node:assert/strict";
import { registerHooks } from "node:module";
import { beforeEach, test } from "node:test";
import { TextBox } from "./textBox.js";

const EDITOR = "export const createEditor = (host, settings) => globalThis.makeEditor(settings);";

registerHooks({
    resolve: (specifier, context, next) => specifier === "./editor.js"
        ? { url: `data:text/javascript,${encodeURIComponent(EDITOR)}`, shortCircuit: true }
        : next(specifier, context),
});

globalThis.MutationObserver = class {
    disconnect() {}

    observe() {}
};
globalThis.window = new EventTarget();
globalThis.document = { getElementById: () => null, activeElement: null };

const { startEditing } = await import("../../wwwroot/js/editing.js");

class FakeElement extends TextBox {
    classList = { add() {}, remove() {}, toggle() {} };

    closest(selector) {
        return selector === ".editor-field" ? new FakeElement() : null;
    }

    getAttribute() {
        return null;
    }

    focus() {}
}

let editor;
let open;

beforeEach(() => {
    const opened = new Promise(resolve => open = resolve);
    globalThis.makeEditor = async ({ onChange }) => {
        await opened;
        editor = {
            dom: new EventTarget(), text: "", shown: [], typed: [], keeps: () => true, focus() {}, destroy() {}, table: () => null, selectedPicture: () => null,
            markdown: () => editor.text,
            show(markdown) {
                editor.text = markdown;
                editor.shown.push(markdown);
            },
            type(words) {
                editor.text = words.replaceAll(">", "\\>");
                editor.typed.push(words);
                onChange();
            },
            press(letter) {
                editor.text += letter;
                onChange();
            },
        };
        return editor;
    };
});

/** A text box the person has started to write in, whose editor is there once open runs. */
function write() {
    const textArea = Object.assign(new FakeElement(), { parentElement: new FakeElement() });
    const editing = startEditing(textArea, {}, { invokeMethodAsync() {} });
    textArea.dispatchEvent(new Event("focus"));
    return { editing, textArea };
}

/** Has the text box hold words the person typed in it. */
function typeIn(textArea, words) {
    Object.getOwnPropertyDescriptor(TextBox.prototype, "value").set.call(textArea, words);
}

/** Waits for the next thing the person can do. */
const settle = () => new Promise(resolve => setTimeout(resolve, 5));

test("a key pressed right after the page empties the text box brings none of its words back", async () => {
    const { textArea } = write();
    open();
    await settle();
    editor.press("Sent");
    await settle();

    textArea.value = "";
    await settle();
    editor.press("k");

    assert.equal(textArea.value, "k");
});

test("a text the page puts in while the editor loads is Markdown, even when the editor is there right after", async () => {
    const { textArea } = write();
    await settle();

    open();
    textArea.value = "> Quoted";
    await settle();

    assert.deepEqual(editor.typed, []);
    assert.equal(editor.shown.at(-1), "> Quoted");
    assert.equal(textArea.value, "> Quoted");
});

test("what the person typed while the editor loads stays words when the page puts the same text in", async () => {
    const { textArea } = write();
    await settle();
    typeIn(textArea, "> not a quote");

    textArea.value = "> not a quote";
    open();
    await settle();

    assert.deepEqual(editor.typed, ["> not a quote"]);
});

test("the editor does not show again what was written in it", async () => {
    const { textArea } = write();
    open();
    await settle();
    editor.press("Hello");
    const { length } = editor.shown;

    textArea.value = "Hello";
    await settle();

    assert.equal(editor.shown.length, length);
});

test("a text the page puts in after the editor left loads nothing", async () => {
    const { editing, textArea } = write();
    open();
    await settle();
    const { length } = editor.shown;
    editing.remove();

    textArea.value = "Late";
    await settle();

    assert.equal(editor.shown.length, length);
});
