import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { list, swap } from "../../wwwroot/js/stored.js";

/** The browser's local storage, whose entries are its own properties. */
class FakeStorage {
    getItem(key) {
        return this[key] ?? null;
    }

    setItem(key, value) {
        this[key] = value;
    }

    removeItem(key) {
        delete this[key];
    }
}

beforeEach(() => {
    globalThis.localStorage = Object.assign(new FakeStorage(), { "text.1": "Ink", "text.2": "Pencil", other: "Chalk" });
});

test("only what starts with the prefix is listed", () => assert.deepEqual(list("text."), { "text.1": "Ink", "text.2": "Pencil" }));

test("a value is replaced or removed only while the expected one stands", () => {
    assert.equal(swap("text.1", "Paint", "Colour"), false);
    assert.equal(swap("text.1", "Ink", "Colour"), true);
    assert.equal(localStorage.getItem("text.1"), "Colour");
    assert.equal(swap("text.1", "Ink", null), false);
    assert.equal(swap("text.1", "Colour", null), true);
    assert.equal(localStorage.getItem("text.1"), null);
});
