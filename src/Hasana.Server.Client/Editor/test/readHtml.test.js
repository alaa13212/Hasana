import assert from "node:assert/strict";
import { registerHooks } from "node:module";
import { test } from "node:test";
import { TextBox } from "./textBox.js";

const EDITOR = `export const createEditor = async () => ({
    dom: new EventTarget(), keeps: () => true, show() {}, focus() {}, table: () => null, html: markdown => "<p>" + markdown + "</p>" });`;

registerHooks({
    resolve: (specifier, context, next) => specifier === "./editor.js"
        ? { url: `data:text/javascript,${encodeURIComponent(EDITOR)}`, shortCircuit: true }
        : next(specifier, context),
});

globalThis.MutationObserver = class {
    observe() {}
};
globalThis.window = new EventTarget();
globalThis.document = { getElementById: () => null, activeElement: null };

const { readHtml, startEditing } = await import("../../wwwroot/js/textarea.js");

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

test("the HTML of a text comes from the editor over the text box, whatever that holds by then, and there is none before the editor is there", async () => {
    const textArea = Object.assign(new FakeElement(), { parentElement: new FakeElement(), value: "Hello" });
    const editing = startEditing(textArea, {}, { invokeMethodAsync() {} });

    assert.equal(readHtml(textArea, "Hello"), null);
    await editing.whenTyped();
    await new Promise(resolve => setTimeout(resolve, 20));

    textArea.value = "";

    assert.equal(readHtml(textArea, "Hello"), "<p>Hello</p>");
});
