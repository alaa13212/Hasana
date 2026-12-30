import assert from "node:assert/strict";
import { test } from "node:test";
import { write } from "./headless.js";

test("the list buttons make a heading an item with the same words", async () => {
    for (const [name, list] of [["bulletList", "- A **big** title\n\nnext"], ["orderedList", "1. A **big** title\n\nnext"]]) {
        const text = await write("## A **big** title\n\nnext", "A big");

        text.press(name);
        assert.equal(text.markdown(), list);

        text.undo();
        assert.equal(text.markdown(), "## A **big** title\n\nnext");
    }
});

test("a list button makes an item of each selected heading and paragraph", async () => {
    const text = await write("# One\n\ntwo\n\n### Three");
    text.select("One", "Three");

    text.press("bulletList");

    assert.equal(text.markdown(), "- One\n- two\n- Three");
});

test("a list button leaves the heading in a list a heading", async () => {
    const text = await write("- one\n\n  # Two", "Two");

    text.press("orderedList");

    assert.equal(text.markdown(), "1. one\n\n   # Two");
});
