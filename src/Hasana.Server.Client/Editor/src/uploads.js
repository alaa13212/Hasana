import { closeHistory, isHistoryTransaction, undoDepth } from "@milkdown/kit/prose/history";
import { Plugin, PluginKey, Selection } from "@milkdown/kit/prose/state";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose } from "@milkdown/kit/utils";

const PLACES = new PluginKey("uploads");
/** What the address of a pasted picture starts with until its place is marked, before its key. */
const PENDING = "pending:";

export function pendingAddressOf(key) {
    return PENDING + key;
}

/**
 * Keeps the places in a text where files will stand once they are uploaded, by the key of each, while the person writes on. A place goes when the
 * text around it is deleted or what brought it is undone. A picture that arrives in a text with a pending address leaves its place, and onArrived
 * hears the keys of those. Each place has the depth of the history it was marked at, and isAlone when nothing in the text changed with it.
 */
export const uploads = ({ onArrived }) => $prose(() => new Plugin({
    key: PLACES,
    state: {
        init: () => [],
        apply(change, places, before) {
            const { add = [], remove = [] } = change.getMeta(PLACES) ?? {};
            const removed = places.findIndex(({ key }) => remove.includes(key));
            const kept = places.flatMap((place, index) => remove.includes(place.key) || isDeleted(change, place, before)
                ? []
                : [{ ...place, position: change.mapping.map(place.position, removed >= 0 && index > removed ? 1 : -1) }]);
            return [...kept, ...add];
        },
    },
    appendTransaction(changes, _, state) {
        const add = [];
        const { tr } = state;
        const depth = undoDepth(state);
        state.doc.descendants((node, position) => {
            if (node.type.name !== "image" || !node.attrs.src.startsWith(PENDING))
                return;

            const place = tr.mapping.map(position);
            tr.delete(place, place + node.nodeSize);
            add.push({ key: node.attrs.src.slice(PENDING.length), position: place, depth });
        });
        const remove = changes.some(isHistoryTransaction) ? keysOf(PLACES.getState(state).filter(place => place.depth > depth)) : [];
        return add.length + remove.length > 0 ? tr.setMeta(PLACES, { add, remove }) : null;
    },
    props: {
        decorations: state => DecorationSet.create(state.doc, PLACES.getState(state).map(({ key, position }) => Decoration.widget(position, placeholder, { key, side: -1 }))),
    },
    view: () => ({
        update({ state }, before) {
            const known = new Set(keysOf(PLACES.getState(before)));
            const arrived = PLACES.getState(state).filter(({ key, isMarked }) => !isMarked && !known.has(key));
            if (arrived.length > 0)
                onArrived(keysOf(arrived));
        },
    }),
}));

/** Marks the cursor as the place of the files with keys. */
export function markPlaces(view, keys) {
    const { tr } = view.state;
    const isAlone = tr.selection.empty;
    if (!isAlone)
        tr.deleteSelection();

    addPlaces(view, closeHistory(tr), { keys, position: tr.selection.from, depth: undoDepth(view.state) + (isAlone ? 0 : 1), isAlone });
}

/** The keys of the files whose places are in the text. */
export function placedKeys(view) {
    return keysOf(PLACES.getState(view.state));
}

/** Marks the end of a text that was shown anew as the place of the files with keys. */
export function restorePlaces(view, keys) {
    const { tr } = view.state;
    if (keys.length > 0)
        addPlaces(view, tr, { keys, position: Selection.atEnd(tr.doc).from, depth: undoDepth(view.state), isAlone: true });
}

/** Puts pieces, or nothing, in the place of the file with key; false when it has none. */
export function fillPlace(view, key, pieces) {
    const { schema, tr } = view.state;
    const place = PLACES.getState(view.state).find(known => known.key === key);
    if (!place)
        return false;

    tr.setMeta(PLACES, { remove: [key] });
    if (pieces) {
        const $place = tr.doc.resolve(place.position);
        const { parent } = $place;
        if (parent.inlineContent && !parent.type.spec.code)
            tr.insert(place.position, pieces);
        else
            tr.insert(parent.type.spec.code ? $place.after() : place.position, schema.nodes.paragraph.create(null, pieces));
    }

    view.dispatch(tr);
    return true;
}

/** Takes away the place right before the cursor; false when there is none. */
export function deletePlace(state, dispatch) {
    const { empty, from } = state.selection;
    const place = PLACES.getState(state).findLast(({ position }) => position === from);
    if (!empty || !place)
        return false;

    dispatch(state.tr.setMeta(PLACES, { remove: [place.key] }));
    return true;
}

/** Takes away the places that were marked together after the last change of the text; false when there are none. */
export function undoPlaces(state, dispatch) {
    const last = PLACES.getState(state).at(-1);
    if (!last?.isAlone || last.depth !== undoDepth(state))
        return false;

    dispatch(state.tr.setMeta(PLACES, { remove: last.together }));
    return true;
}

function addPlaces(view, change, { keys, ...place }) {
    view.dispatch(change.setMeta(PLACES, { add: keys.map(key => ({ ...place, key, together: keys, isMarked: true })) }));
}

function keysOf(places) {
    return places.map(({ key }) => key);
}

/** Whether change deletes the text on both sides of a place, or all the text of its paragraph while that was selected. */
function isDeleted(change, { position }, { doc, selection }) {
    const { deletedAcross, deletedBefore, deletedAfter } = change.mapping.mapResult(position, -1);
    if (deletedAcross || !(deletedBefore || deletedAfter) || selection.empty)
        return deletedAcross;

    const $place = doc.resolve(position);
    return selection.from <= $place.start() && selection.to >= $place.end();
}

function placeholder() {
    const dom = document.createElement("span");
    dom.className = "editor-upload loading loading-spinner loading-xs";
    return dom;
}
