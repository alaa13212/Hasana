import assert from "node:assert/strict";
import { test } from "node:test";
import { textBoxWith } from "./fakeEditor.js";
import { readHtml, startEditing } from "../../wwwroot/js/textarea.js";

globalThis.makeEditor = async () => ({
    dom: new EventTarget(), keeps: () => true, show() {}, focus() {}, table: () => null, html: markdown => `<p>${markdown}</p>`,
});

test("the HTML of a text comes from the editor over the text box, whatever that holds by then, and there is none before the editor is there", async () => {
    const textArea = textBoxWith("Hello");
    const editing = startEditing(textArea, {}, { invokeMethodAsync() {} });

    assert.equal(readHtml(textArea, "Hello"), null);
    await editing.whenTyped();
    await new Promise(resolve => setTimeout(resolve, 20));

    textArea.value = "";

    assert.equal(readHtml(textArea, "Hello"), "<p>Hello</p>");
});
