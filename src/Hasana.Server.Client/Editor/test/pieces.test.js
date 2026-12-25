import assert from "node:assert/strict";
import { test } from "node:test";
import { Schema } from "@milkdown/kit/prose/model";
import { EditorState, TextSelection } from "@milkdown/kit/prose/state";
import { deletePieceBefore } from "../src/pieces.js";
import { uploads } from "../src/uploads.js";

globalThis.Node = { ELEMENT_NODE: 1 };
const PLACES = uploads({ onArrived() {} });
await PLACES({ wait: async () => {}, update() {} })();

const SCHEMA = new Schema({
    nodes: {
        doc: { content: "paragraph+" },
        paragraph: { content: "inline*" },
        text: { group: "inline" },
        mention: { group: "inline", inline: true, atom: true },
    },
});
/** The places before "ask ", the mention, " now" and the end. */
const START = 1;
const MENTION = 5;
const AFTER_MENTION = 6;
const END = 10;

test("the delete key of a phone takes the mention before the cursor whole", () => {
    const { view, press } = write(AFTER_MENTION);

    assert.equal(press("deleteContentBackward"), true);

    assert.equal(textOf(view), "ask  now");
});

test("the delete key of a phone leaves a letter to the browser", () => {
    const { view, press } = write(END);

    assert.equal(press("deleteContentBackward", [END - 1, END]), false);

    assert.equal(textOf(view), "ask @ now");
});

test("a swipe on the delete key that reaches a mention takes it with the words on the way", () => {
    const { view, press } = write(END);

    assert.equal(press("deleteWordBackward", [MENTION, END]), true);

    assert.equal(textOf(view), "ask ");
});

test("a swipe that reaches no mention, and what is typed, are left to the browser", () => {
    const { view, press } = write(END);

    assert.equal(press("deleteWordBackward", [AFTER_MENTION, END]), false);
    assert.equal(press("insertText", [MENTION, END]), false);

    assert.equal(textOf(view), "ask @ now");
});

test("a delete of a selection with a mention in it takes all that is selected", () => {
    const { view, press } = write(START, END);

    assert.equal(press("deleteContentForward"), true);

    assert.equal(textOf(view), "");
});

/** An editor with a mention between words, with what is between start and end selected; press sends it what a phone's keyboard does. */
function write(start, end = start) {
    const doc = SCHEMA.node("doc", null, [SCHEMA.node("paragraph", null, [SCHEMA.text("ask "), SCHEMA.node("mention"), SCHEMA.text(" now")])]);
    const view = {
        state: EditorState.create({ doc, selection: TextSelection.create(doc, start, end), plugins: [PLACES.plugin()] }),
        dispatch: change => view.state = view.state.apply(change),
        dom: { contains: () => true, ownerDocument: { getSelection: () => ({ isCollapsed: true }) } },
        posAtDOM: (_, offset) => offset,
    };
    return {
        view,
        press(inputType, reached) {
            let isStopped = false;
            const text = { parentElement: { closest: () => null } };
            const ranges = reached ? [{ startContainer: text, startOffset: reached[0], endContainer: text, endOffset: reached[1] }] : [];
            const isTaken = deletePieceBefore(view, { inputType, getTargetRanges: () => ranges, preventDefault: () => isStopped = true });
            assert.equal(isStopped, isTaken);
            return isTaken;
        },
    };
}

function textOf({ state }) {
    return state.doc.textBetween(0, state.doc.content.size, "\n", "@");
}
