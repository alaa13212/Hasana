import assert from "node:assert/strict";
import { test } from "node:test";
import { autoSave } from "../../wwwroot/js/elements.js";

/** A form in the page whose text saves as focus leaves it, with what it was sent and told. */
function open() {
    const root = Object.assign(new EventTarget(), { dataset: {} });
    globalThis.document = { hasFocus: () => true, getElementById: () => root };
    const heard = [];
    let uploads = null;
    const form = {
        classList: { contains: name => name === "autosave" },
        dataset: {},
        contains: other => other === field,
        querySelector: () => uploads,
        requestSubmit() {
            heard.push("submit");
            tell("submit", form);
        },
        dispatchEvent: ({ type }) => heard.push(type),
    };
    const field = { form, value: "old", closest: () => null, dispatchEvent() {} };
    autoSave("pane");
    return {
        heard,
        type: words => field.value = words,
        upload: () => uploads = {},
        enter: () => tell("focusin", field),
        leave: () => tell("focusout", field),
        send: () => tell("submit", form),
    };

    function tell(type, target) {
        root.dispatchEvent(Object.defineProperty(new Event(type), "target", { value: target }));
    }
}

test("returning to a text stops the save that waits for its file, and leaving it again saves it", () => {
    const { heard, type, upload, enter, leave } = open();
    enter();
    type("new");
    upload();

    leave();
    enter();
    assert.deepEqual(heard, ["submit", "reset"]);

    leave();
    assert.deepEqual(heard, ["submit", "reset", "submit"]);
});

test("returning to a text that waits for no file, or was sent by the person, stops nothing", () => {
    const saved = open();
    saved.enter();
    saved.type("new");
    saved.leave();
    saved.enter();
    assert.deepEqual(saved.heard, ["submit"]);

    const sent = open();
    sent.enter();
    sent.type("new");
    sent.upload();
    sent.send();
    sent.leave();
    sent.enter();
    assert.deepEqual(sent.heard, ["submit"]);
});
