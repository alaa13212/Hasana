import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { textBoxWith } from "./fakeEditor.js";
import { TextBox } from "./textBox.js";
import { startEditing } from "../../wwwroot/js/editing.js";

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
    const textArea = textBoxWith("");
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

test("a text the page puts in while the editor loads is hidden until the editor shows it", async () => {
    const { textArea } = write();
    const { classList } = textArea.parentElement;
    await settle();
    assert.equal(classList.contains("is-loading"), false);

    textArea.value = "> Quoted";
    await settle();
    assert.equal(classList.contains("is-loading"), true);

    open();
    await settle();
    assert.equal(classList.contains("is-loading"), false);
});

test("words typed while the editor loads are in sight, after a text of the page and once it empties the box", async () => {
    const { textArea } = write();
    const { classList } = textArea.parentElement;
    textArea.value = "> Quoted";
    await settle();

    typeIn(textArea, "> Quoted, and");
    textArea.dispatchEvent(new Event("input"));
    assert.equal(classList.contains("is-loading"), false);

    textArea.value = "> Quoted again";
    await settle();
    assert.equal(classList.contains("is-loading"), true);
    textArea.value = "";
    await settle();
    assert.equal(classList.contains("is-loading"), false);
});

test("a text the page puts in once the editor could not load is in sight", async () => {
    globalThis.makeEditor = () => Promise.reject(new Error("No editor"));
    const { textArea } = write();
    await settle();

    textArea.value = "> Quoted";
    await settle();

    assert.equal(textArea.parentElement.classList.contains("is-loading"), false);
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
