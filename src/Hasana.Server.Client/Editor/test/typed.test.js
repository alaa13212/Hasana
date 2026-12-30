import assert from "node:assert/strict";
import { test } from "node:test";
import { startEditing } from "../../wwwroot/js/editing.js";
import { ClassList, TextBox } from "./textBox.js";

const MENU = { id: "menu", listId: "menu-options", optionId: "menu-option-0" };

globalThis.MutationObserver = class {
    disconnect() {}

    observe() {}
};
globalThis.document = { hasFocus: () => true, getElementById: () => null };

class FakeElement extends TextBox {
    classList = new ClassList();

    closest() {
        return this;
    }

    contains() {
        return true;
    }

    toggleAttribute() {}

    setAttribute() {}

    removeAttribute() {}
}

class FakeTextArea extends FakeElement {
    parentElement = new FakeElement();
    selectionStart = 0;

    get selectionEnd() {
        return this.selectionStart;
    }

    closest() {
        return null;
    }

    focus() {}

    setRangeText(text, start, end) {
        super.value = this.value.slice(0, start) + text + this.value.slice(end);
        this.selectionStart = start + text.length;
    }
}

/** An empty plain text box a person writes in, with what the page is told is typed. */
function write() {
    const textArea = new FakeTextArea();
    const told = [];
    const editing = startEditing(textArea, {}, { invokeMethodAsync: (name, value) => name === "TypedAsync" && told.push(value) });
    return {
        editing,
        told,
        textArea,
        type(words) {
            for (const letter of words) {
                textArea.setRangeText(letter, textArea.selectionStart, textArea.selectionStart);
                textArea.dispatchEvent(new Event("input"));
            }
        },
        erase() {
            textArea.setRangeText("", textArea.selectionStart - 1, textArea.selectionStart);
            textArea.dispatchEvent(new Event("input"));
        },
        escape() {
            textArea.parentElement.dispatchEvent(Object.assign(new Event("keydown", { cancelable: true }), { key: "Escape" }));
            editing.showBox(null);
        },
    };
}

test("a / after a space opens its menu though an unpicked @ stands before it", () => {
    const { told, type } = write();

    type("ask @home first /quote");

    assert.deepEqual(told.slice(-7), ["@home first ", "/", "/q", "/qu", "/quo", "/quot", "/quote"]);
});

test("an @ opens its menu though an unpicked / stands before it", () => {
    const { told, type } = write();

    type("/nothing (@sara");

    assert.equal(told.at(-1), "@sara");
});

test("a / inside a word belongs to the name that is typed", () => {
    const { told, type } = write();

    type("@design/build");

    assert.equal(told.at(-1), "@design/build");
});

test("a / opens its menu after the @ menu was closed with Escape, which stays closed for that @", () => {
    const { editing, told, type, erase, escape } = write();
    type("ask @home");
    editing.showBox(MENU);

    escape();
    type(" first");
    assert.equal(told.at(-1), null);
    type(" /q");
    assert.equal(told.at(-1), "/q");
    erase();
    erase();
    assert.equal(told.at(-1), null);
});

test("the first press of the @ button after an unpicked @ types a new one", () => {
    const { editing, told, textArea, type } = write();
    type("ask @home first");
    editing.showBox(null);

    editing.typeSign("@");

    assert.equal(textArea.value, "ask @home first @");
    assert.equal(told.at(-1), "@");
});

test("the @ button closes the menu that shows, and asks again for the one of an @ that shows none", () => {
    const { editing, told, textArea, type } = write();
    type("@");
    editing.typeSign("@");
    assert.deepEqual(told, ["@", "@"]);

    editing.showBox(MENU);
    editing.typeSign("@");

    assert.deepEqual(told, ["@", "@", null]);
    assert.equal(textArea.value, "@");
});

test("the @ button adds a space only after a word, a closing mark or a mention", () => {
    for (const before of ["", " ", "(", "[", "«", "“", "\"", "'", "مرحبا،"])
        assert.equal(pressedAfter(before), `${before}@`);

    for (const before of ["see", "انظر", "(see)", "see.", "\ufffc"])
        assert.equal(pressedAfter(before), `${before} @`);
});

function pressedAfter(before) {
    const { editing, textArea, type } = write();
    type(before);
    editing.typeSign("@");
    return textArea.value;
}
