import assert from "node:assert/strict";
import { test } from "node:test";
import { autoSave, focusIfLost, focusUnlessMoved, noteFocus, openOnClick } from "../../wwwroot/js/elements.js";

/** A form in the page whose answer saves as focus leaves it, with what it was sent and told. */
function open() {
    const root = Object.assign(new EventTarget(), { dataset: {} });
    globalThis.document = { getElementById: () => root };
    const heard = [];
    const form = {
        classList: { contains: name => name === "autosave" },
        contains: other => other === field,
        requestSubmit: () => heard.push(`submit ${field.value}`),
    };
    const field = { form, value: "old", dispatchEvent: ({ type }) => heard.push(type) };
    autoSave("pane");
    return {
        heard,
        type: words => field.value = words,
        enter: () => tell("focusin"),
        leave: (relatedTarget = null) => tell("focusout", relatedTarget),
    };

    function tell(type, relatedTarget) {
        const event = Object.defineProperty(new Event(type), "target", { value: field });
        root.dispatchEvent(Object.assign(event, { relatedTarget }));
    }
}

test("a changed answer is sent once focus leaves it, and one only looked at is not", () => {
    const { heard, type, enter, leave } = open();
    enter();
    leave();
    assert.deepEqual(heard, []);

    enter();
    type("new");
    leave();
    assert.deepEqual(heard, ["change", "submit new"]);
});

test("a dialog that gives focus back sends nothing, and the answer is sent once the person leaves it after that", () => {
    const { heard, type, enter, leave } = open();
    enter();
    type("new");

    leave({ closest: () => ({}) });
    assert.deepEqual(heard, []);
    enter();
    leave();
    assert.deepEqual(heard, ["change", "submit new"]);
});

/** A section of the page whose text opens its editor on a click, with how often its button was pressed. */
function read() {
    const pressed = [];
    const button = { click: () => pressed.push("edit") };
    const text = { getBoundingClientRect: () => ({ top: 0, height: 20 }) };
    const section = Object.assign(new EventTarget(), { dataset: { editBy: "edit" }, querySelector: () => text });
    globalThis.document = { getElementById: id => ({ section, edit: button })[id] ?? null };
    globalThis.getSelection = () => ({ isCollapsed: true });
    openOnClick("section");
    return {
        pressed,
        section,
        click: link => section.dispatchEvent(Object.defineProperty(new Event("click"), "target", { value: { closest: () => link } })),
    };
}

test("a click on a text opens it, and one on a link in it or selecting words does not", () => {
    const { pressed, click } = read();
    click({});
    globalThis.getSelection = () => ({ isCollapsed: false });
    click(null);
    assert.deepEqual(pressed, []);

    globalThis.getSelection = () => ({ isCollapsed: true });
    click(null);
    assert.deepEqual(pressed, ["edit"]);
});

test("a click opens nothing while the section names no button, as while the person writes in it", () => {
    const { pressed, section, click } = read();
    delete section.dataset.editBy;

    click(null);

    assert.deepEqual(pressed, []);
});

test("focus that nothing holds goes to an element without moving the page, and focus held elsewhere stays", () => {
    const body = {};
    const asked = [];
    globalThis.document = { body, activeElement: body, getElementById: id => ({ focus: how => asked.push([id, how]) }) };
    focusIfLost("edit");
    assert.deepEqual(asked, [["edit", { preventScroll: true }]]);

    document.activeElement = {};
    focusIfLost("edit");
    assert.equal(asked.length, 1);
});

test("focus still where it was noted, or held by nothing, goes to the element, and focus moved since stays", () => {
    const body = {};
    const quote = {};
    const asked = [];
    globalThis.document = { body, activeElement: quote, getElementById: id => ({ focus: () => asked.push(id) }) };
    noteFocus();
    focusUnlessMoved("still");

    noteFocus();
    document.activeElement = body;
    focusUnlessMoved("lost");

    document.activeElement = quote;
    noteFocus();
    document.activeElement = {};
    focusUnlessMoved("moved");

    assert.deepEqual(asked, ["still", "lost"]);
});
