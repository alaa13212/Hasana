import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { LEAVING, watchHidden, watchLeft } from "../../wwwroot/js/page.js";

beforeEach(() => {
    globalThis.document = new EventTarget();
    globalThis.window = new EventTarget();
});

for (const [name, watch, method] of [["hidden", watchHidden, "HiddenAsync"], ["left", watchLeft, "LeftAsync"]]) {
    test(`a page that is closed is told it is ${name} after a text opened later handed over its words`, () => {
        const told = [];
        const { remove } = watch({ invokeMethodAsync: heard => told.push(heard) });
        window.addEventListener(LEAVING, () => told.push("words"));

        window.dispatchEvent(new Event("pagehide"));
        remove();
        window.dispatchEvent(new Event("pagehide"));

        assert.deepEqual(told, ["words", method]);
    });
}
