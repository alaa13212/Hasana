import assert from "node:assert/strict";
import { test } from "node:test";
import { textBoxWith } from "./fakeEditor.js";

const { offerFiles, startEditing } = await import("../../wwwroot/js/textarea.js");

/** Offers a file to a text whose editor loads until made ends, and answers what the page was told, in order. */
function offer(made) {
    const told = [];
    const listener = { invokeMethodAsync: async (name, files) => void told.push(name === "FilesOfferedAsync" ? [name, files[0].name] : name) };
    const textArea = textBoxWith("");
    globalThis.makeEditor = () => made;
    const editing = startEditing(textArea, { canTakeFiles: true }, listener);
    const source = { files: [{ name: "hero.png", size: 5 }], value: "hero.png" };
    return { told, editing, source, offering: offerFiles(textArea, source) };
}

test("the page hears of picked files before the editor has loaded, and is offered them when it does not load", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    const { told, source, offering } = offer(promise);
    assert.deepEqual(told, ["FilesComingAsync"]);
    assert.equal(source.value, "");

    reject(new Error("offline"));

    assert.equal(await offering, true);
    assert.deepEqual(told, ["FilesComingAsync", "PlainAsync", ["FilesOfferedAsync", "hero.png"]]);
});

test("files picked for a text that left the page are not offered", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    const { told, editing, offering } = offer(promise);

    editing.remove();
    reject(new Error("offline"));

    await offering;
    assert.deepEqual(told, ["FilesComingAsync"]);
});
