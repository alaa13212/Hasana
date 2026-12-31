import assert from "node:assert/strict";
import { test } from "node:test";
import { textBoxWith } from "./fakeEditor.js";

/** Ends once everything that waits for nothing more has run. */
const settled = () => new Promise(resolve => setTimeout(resolve));

const { offerFiles, startEditing } = await import("../../wwwroot/js/textarea.js");

/** What happens to a file pasted into textArea. */
function paste(textArea) {
    const files = [{ name: "hero.png", size: 5 }];
    const event = Object.assign(new Event("paste", { cancelable: true }), { clipboardData: { files, types: ["Files"] } });
    textArea.parentElement.dispatchEvent(event);
}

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

test("the page hears of pasted files before the editor has loaded, and is offered them when it does not load", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    const { told } = offer(promise, paste);
    assert.deepEqual(told, ["FilesComingAsync"]);

    reject(new Error("offline"));
    await settled();

    assert.deepEqual(told, ["FilesComingAsync", "PlainAsync", ["FilesOfferedAsync", "hero.png"]]);
});

test("pasted files are offered when the loaded editor cannot show the text", async t => {
    const error = t.mock.method(console, "error", () => {});
    const { told } = offer(Promise.resolve({ dom: new EventTarget(), keeps: () => true, show: () => { throw new Error("broken"); }, showsFile: () => true, markPlaces: () => { throw new Error("broken"); } }), paste);

    await settled();

    assert.deepEqual(told, ["FilesComingAsync", ["FilesOfferedAsync", "hero.png"]]);
    assert.equal(error.mock.callCount(), 2);
});

test("a text takes the focus as files are given to it, and not again once its editor has loaded", async t => {
    t.mock.method(console, "error", () => {});
    const { promise, reject } = Promise.withResolvers();
    let focusCount = 0;
    const { told } = offer(promise, textArea => {
        textArea.focus = () => focusCount++;
        paste(textArea);
    });
    assert.equal(focusCount, 1);

    reject(new Error("offline"));
    await settled();

    assert.equal(told.length, 3);
    assert.equal(focusCount, 1);
});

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
