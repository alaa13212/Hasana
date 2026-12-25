import { isInTable } from "@milkdown/kit/prose/tables";
import { deletePlace } from "./uploads.js";

const PIECES = ["mention", "image"];
const PIECE_ELEMENTS = ".mention, .editor-file";
const DELETES = /^delete(?:Content|Word|SoftLine|HardLine)/;

/** Takes out the mention, picture or place of a file on its way right before the cursor, whole. */
export function deletePiece(state, dispatch) {
    if (deletePlace(state, dispatch))
        return true;

    const { empty, $from } = state.selection;
    if (!empty || !isPiece($from.nodeBefore))
        return false;

    dispatch(state.tr.delete($from.pos - $from.nodeBefore.nodeSize, $from.pos).scrollIntoView());
    return true;
}

/** Does what deletePiece does for a phone's keyboard, which sends no key, and takes out whole each piece that a swipe on its delete key reaches. */
export function deletePieceBefore(view, event) {
    if (!DELETES.test(event.inputType) || !((event.inputType === "deleteContentBackward" && deletePiece(view.state, view.dispatch)) || deleteReached(view, event)))
        return false;

    event.preventDefault();
    return true;
}

/** Deletes what event is about to when a piece is in it; the browser deletes the rest. */
function deleteReached(view, event) {
    const { state } = view;
    const { selection } = state;
    const spans = [[selection.from, selection.to], ...[...event.getTargetRanges?.() ?? [], ...shownRanges(view)].map(range => spanOf(view, range))];
    const from = Math.min(...spans.map(([start]) => start));
    const to = Math.max(...spans.map(([, end]) => end));
    let hasPiece = false;
    state.doc.nodesBetween(from, to, node => {
        hasPiece ||= isPiece(node);
    });
    if (!hasPiece || (isInTable(state) && !state.doc.resolve(from).sameParent(state.doc.resolve(to))))
        return false;

    view.dispatch(state.tr.delete(from, to).scrollIntoView());
    return true;
}

/** What the browser shows selected, which a phone's keyboard may have changed since the editor last read it. */
function shownRanges(view) {
    const selection = view.dom.ownerDocument.getSelection();
    return selection.isCollapsed || !view.dom.contains(selection.anchorNode) ? [] : [selection.getRangeAt(0)];
}

/** The places in the text where range starts and ends, with all of a piece that either is in. */
function spanOf(view, { startContainer, startOffset, endContainer, endOffset }) {
    return [placeOf(view, startContainer, startOffset, false), placeOf(view, endContainer, endOffset, true)];
}

function placeOf(view, node, offset, isEnd) {
    const piece = (node.nodeType === Node.ELEMENT_NODE ? node : node.parentElement).closest(PIECE_ELEMENTS);
    if (!piece || !view.dom.contains(piece))
        return view.posAtDOM(node, offset, isEnd ? 1 : -1);

    const start = view.posAtDOM(piece.parentNode, [...piece.parentNode.childNodes].indexOf(piece));
    return isEnd ? start + 1 : start;
}

function isPiece(node) {
    return PIECES.includes(node?.type.name);
}
