import { Plugin } from "@milkdown/kit/prose/state";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose } from "@milkdown/kit/utils";

/** The share of right-to-left words, in percent, from which a text is right to left, as WordTally has it on the server. */
const RIGHT_TO_LEFT_PERCENT = 40;
const FIRST_LETTER = /\p{L}/u;
const RIGHT_TO_LEFT = /[\u0590-\u08FF\uFB1D-\uFDFF\uFE70-\uFEFF\u{10800}-\u{10FFF}\u{1E800}-\u{1EFFF}]/u;
/** The web addresses that WebAddressExtensions finds on the server. */
const WEB_ADDRESS = /(?<![A-Za-z0-9])(?:https?:\/\/|www\.)[\p{L}\p{N}[][^\s<>"«»“”،؛؟]*/giu;
const LISTS = ["bullet_list", "ordered_list"];
const WHOLES = ["blockquote", "table"];
const CELLS = ["table_cell", "table_header"];

/** Shows each part of the text in the direction the server gives it, and an empty text in the direction of the page. */
export const directions = $prose(() => new Plugin({
    state: { init: (_, state) => directionsOf(state.doc), apply: (change, shown) => change.docChanged ? directionsOf(change.doc) : shown },
    props: {
        decorations(state) {
            return this.getState(state);
        },
    },
}));

/** Whether nothing is written in a text. */
export function isBlank(doc) {
    return doc.childCount === 1 && doc.firstChild.type.name === "paragraph" && doc.firstChild.content.size === 0;
}

function directionsOf(doc) {
    const marks = [];
    markBlocks(doc, 0, { previous: isBlank(doc) ? document.documentElement.dir || "ltr" : directionOf(doc) ?? "ltr" });
    return DecorationSet.create(doc, marks);

    /** Marks each block in parent, whose content starts at start, and returns the direction of the last. */
    function markBlocks(parent, start, place) {
        parent.forEach((block, offset) => {
            place = { ...place, previous: markBlock(block, start + offset, place) };
        });
        return place.previous;
    }

    function markBlock(block, position, { previous, list }) {
        const type = block.type.name;
        if (LISTS.includes(type)) {
            const side = list ?? directionOf(block) ?? previous;
            mark(block, position, side);
            markBlocks(block, position + 1, { previous: side, list: side });
            return side;
        }

        const own = directionOf(block) ?? previous;
        if (WHOLES.includes(type)) {
            mark(block, position, own);
            markBlocks(block, position + 1, { previous: own });
            return own;
        }

        if (CELLS.includes(type) || (block.isTextblock && !block.type.spec.code)) {
            mark(block, position, own, Boolean(list && list !== own));
            return own;
        }

        return block.isTextblock ? previous : markBlocks(block, position + 1, { previous, list });
    }

    function mark(block, position, dir, isOtherSide = false) {
        marks.push(Decoration.node(position, position + block.nodeSize, isOtherSide ? { dir, class: "is-other-side" } : { dir }));
    }
}

/** The direction a name takes from its first letter, as the page gives one it shows outside the editor. */
export function directionOfName(name) {
    return RIGHT_TO_LEFT.test(FIRST_LETTER.exec(name)?.[0] ?? "") ? "rtl" : "ltr";
}

/** The direction the words of a node give it, its code, web addresses and mentions aside; null when it has none. */
function directionOf(node) {
    let words = 0;
    let rightToLeft = 0;
    for (const word of wordsOf(node).replace(WEB_ADDRESS, " ").split(/\s+/)) {
        const letter = FIRST_LETTER.exec(word)?.[0];
        if (!letter)
            continue;

        words++;
        if (RIGHT_TO_LEFT.test(letter))
            rightToLeft++;
    }

    if (words === 0)
        return null;

    return rightToLeft * 100 >= words * RIGHT_TO_LEFT_PERCENT ? "rtl" : "ltr";
}

function wordsOf(node) {
    if (node.isText)
        return node.marks.some(mark => mark.type.spec.code || mark.type.name === "inlineCode") ? " " : node.text;

    if (node.isInline || node.type.spec.code)
        return " ";

    let words = "";
    node.forEach(child => words += wordsOf(child));
    return `${words} `;
}
