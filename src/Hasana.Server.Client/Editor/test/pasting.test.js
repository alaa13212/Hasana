import assert from "node:assert/strict";
import { test } from "node:test";
import { write } from "./headless.js";

test("each web address inside pasted words is a link, without the marks after it", async () => {
    assert.equal(await pasted("See https://example.com/a?b=1&c=2 and www.example.com."), "See <https://example.com/a?b=1&c=2> and [www.example.com](https://www.example.com).");
    assert.equal(await pasted("(http://example.com/a_(b)), then"), "(<http://example.com/a_(b)>), then");
    assert.equal(await pasted("انظر www.example.com، ثم"), "انظر [www.example.com](https://www.example.com)، ثم");
    assert.equal(await pasted("first www.a.com\nsecond www.b.com"), "first [www.a.com](https://www.a.com)\n\nsecond [www.b.com](https://www.b.com)");
});

test("an address in pasted code, or linked already, stays as it is", async () => {
    for (const text of ["`www.example.com` it", "```\nhttps://example.com it\n```", "[www.example.com](https://other.example) it"])
        assert.equal(await pasted(text), text);

    const code = await write("```\nrun it\n```", "run ");
    code.paste("https://example.com, ");
    assert.equal(code.markdown(), "```\nrun https://example.com,it\n```");
});

test("addresses are linked in pasted Markdown too", async () => {
    assert.equal(await pasted("- **see** www.example.com now"), "- **see** [www.example.com](https://www.example.com) now");
});

test("marks inside a pasted address are part of it", async () => {
    assert.equal(await pasted("See https://a.example/__main__.html now"), "See <https://a.example/__main__.html> now");
    assert.equal(await pasted("- **see** https://a.example/_next_/*b*/~~c~~ now"), "- **see** <https://a.example/_next_/*b*/~~c~~> now");
});

test("marks around a pasted address, or after a link, format its words", async () => {
    assert.equal(await pasted("see **www.a.com** now"), "see **[www.a.com](https://www.a.com)** now");
    assert.equal(await pasted("[a](https://a.example)**b** c"), "[a](https://a.example)**b** c");
});

test("letters that run on from the word before the cursor are no address, as when typed", async () => {
    const text = await write("foo", "foo");

    text.paste("www.a.com and www.b.com");

    assert.equal(text.markdown(), "foowww.a.com and [www.b.com](https://www.b.com)");
});

test("words pasted without their formatting get no links", async () => {
    const text = await write("");

    text.paste("see https://example.com now", true);

    assert.doesNotMatch(text.markdown(), /<|\]\(/);
});

test("undo takes back a paste with its links at once", async () => {
    const text = await write("before", "before");
    text.paste(" www.example.com now");

    text.undo();

    assert.equal(text.markdown(), "before");
});

test("words that a phone's keyboard gives at once are linked, and a word alone is left to the editor", async () => {
    const text = await write("");

    assert.equal(text.type("see there"), false);
    assert.equal(text.type("see www.example.com now"), true);

    assert.equal(text.markdown(), "see [www.example.com](https://www.example.com) now");
});

test("a pasted checklist becomes a plain list", async () => {
    assert.equal(await pasted("- [ ] first\n- [x] second\n  - [X] inner"), "- first\n- second\n  - inner");
    assert.equal(await pasted("1. [ ] **first**\n2. [x] www.example.com"), "1. **first**\n2. [www.example.com](https://www.example.com)");
});

test("boxes in code, escaped or outside a list stay as text", async () => {
    assert.equal(await pasted("- `[ ]` code\n- \\[ ] words"), "- `[ ]` code\n- \\[ ] words");
    assert.equal(await pasted("```\n- [ ] first\n```"), "```\n- [ ] first\n```");
    assert.equal(await pasted("**now** [x] done"), "**now** \\[x] done");
});

test("an item with only a box becomes an empty one that keeps the list under it", async () => {
    assert.equal(await pasted("- [ ]\n- [x] second"), "-\n- second");
});

async function pasted(words) {
    const text = await write("");
    text.paste(words);
    return text.markdown();
}
