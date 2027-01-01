import assert from "node:assert/strict";
import { test } from "node:test";
import { textBoxWith } from "./fakeEditor.js";

const { offerFiles, startEditing } = await import("../../wwwroot/js/textarea.js");

/** Gives a file, by default from a file input beside it, to a text whose editor loads until made ends, and answers what the page was told, in order. */
function offer(made, give = offerFiles) {
    const told = [];
    const listener = { invokeMethodAsync: async (name, files) => void told.push(name === "FilesOfferedAsync" ? [name, files[0].name] : name) };
    const textArea = textBoxWith("");
    globalThis.makeEditor = () => made;
    const editing = startEditing(textArea, { canTakeFiles: true }, listener);
    const source = { files: [{ name: "hero.png", size: 5 }], value: "hero.png" };
    return { told, editing, source, textArea, offering: give(textArea, source) };
}

test("files picked in a file input, which the page knows are coming, are offered without taking the focus when the editor does not load", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    let focusCount = 0;
    const { told, source, offering } = offer(promise, (textArea, picked) => {
        textArea.focus = () => focusCount++;
        return offerFiles(textArea, picked);
    });
    assert.deepEqual(told, []);

    reject(new Error("offline"));

    assert.equal(await offering, true);
    assert.equal(focusCount, 0);
    assert.equal(source.value, "");
    assert.deepEqual(told, ["PlainAsync", ["FilesOfferedAsync", "hero.png"]]);
});

for (const [now, files] of [["gone from", []], ["replaced in", [{ name: "other.png", size: 5 }]]]) {
    test(`picked files that are ${now} the input by the time the editor answers are not offered`, async t => {
        t.mock.method(console, "error", () => {});
        const { promise, reject } = Promise.withResolvers();
        const { told, source, offering } = offer(promise);

        source.files = files;
        reject(new Error("offline"));

        assert.equal(await offering, false);
        assert.deepEqual(told, ["PlainAsync"]);
        assert.equal(source.files, files);
    });
}

test("files picked for a text that left the page are not offered", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    const { told, editing, offering } = offer(promise);

    editing.remove();
    reject(new Error("offline"));

    assert.equal(await offering, false);
    assert.deepEqual(told, []);
});
