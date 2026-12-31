import assert from "node:assert/strict";
import { test } from "node:test";
import { format, offerFiles, setLink } from "../../wwwroot/js/textarea.js";

/** A plain text box whose browser can take back what its commands typed, and nothing typed another way. */
class FakeTextArea {
    selectionStart = 0;
    selectionEnd = 0;
    commands = [];

    constructor(value) {
        this.value = value;
    }

    focus() {
        document.activeElement = this;
    }

    setSelectionRange(start, end) {
        this.selectionStart = start;
        this.selectionEnd = end;
    }

    setRangeText() {
        assert.fail("the browser cannot take this back");
    }

    get selected() {
        return this.value.slice(this.selectionStart, this.selectionEnd);
    }
}

globalThis.document = {
    activeElement: null,
    execCommand(name, _, text = "") {
        const box = document.activeElement;
        const { selectionStart: start, selectionEnd: end, value } = box;
        box.commands.push(name);
        box.value = value.slice(0, start) + text + value.slice(end);
        box.setSelectionRange(start + text.length, start + text.length);
        return true;
    },
};

test("each format is typed as the browser's own command, with the same words selected after it", async () => {
    for (const [name, value, selected] of [["bold", "one **two**", "two"], ["codeBlock", "one ```\ntwo\n```", "two"], ["bulletList", "- one two", "- one two"], ["divider", "one two\n\n---\n\n", ""]]) {
        const textArea = write("one two", 4, 7);

        assert.equal(await format(textArea, name), value);

        assert.equal(textArea.selected, selected);
        assert.deepEqual(textArea.commands, ["insertText"]);
    }
});

test("a text box whose editing was never started leaves the picked files where they are", async () => {
    const source = { files: [{ name: "hero.png" }], value: "hero.png" };

    assert.equal(await offerFiles(write("", 0, 0), source), false);

    assert.equal(source.value, "hero.png");
});

test("taking the only mark off an empty line deletes it", async () => {
    const textArea = write("- ", 2, 2);

    assert.equal(await format(textArea, "bulletList"), "");

    assert.deepEqual(textArea.commands, ["delete"]);
});

test("a link takes the place of the selected words, without the spaces around them", async () => {
    const textArea = write("see this page", 3, 8);

    assert.equal(await setLink(textArea, { words: "this", address: "https://example.com" }), "see [this](<https://example.com>) page");
});

function write(value, start, end) {
    const textArea = new FakeTextArea(value);
    textArea.setSelectionRange(start, end);
    return textArea;
}
