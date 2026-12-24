import { Plugin, PluginKey } from "@milkdown/kit/prose/state";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose } from "@milkdown/kit/utils";

const PLACES = new PluginKey("uploads");
/** What the address of a pasted picture starts with until its place is marked, before its key. */
const PENDING = "pending:";

export function pendingAddressOf(key) {
    return PENDING + key;
}

/**
 * Keeps the places in a text where files will stand once they are uploaded, by the key of each, while the person writes on. A picture that arrives
 * in a text with a pending address leaves its place, and onArrived hears the keys of those.
 */
export const uploads = ({ onArrived }) => $prose(() => new Plugin({
    key: PLACES,
    state: {
        init: () => [],
        apply(change, places) {
            const { add = [], remove } = change.getMeta(PLACES) ?? {};
            const removed = places.findIndex(({ key }) => key === remove);
            const kept = places.map((place, index) => ({ ...place, position: change.mapping.map(place.position, removed >= 0 && index > removed ? 1 : -1) }));
            return [...kept.filter(({ key }) => key !== remove), ...add];
        },
    },
    appendTransaction(_, before, state) {
        const add = [];
        const { tr } = state;
        state.doc.descendants((node, position) => {
            if (node.type.name !== "image" || !node.attrs.src.startsWith(PENDING))
                return;

            const place = tr.mapping.map(position);
            tr.delete(place, place + node.nodeSize);
            add.push({ key: node.attrs.src.slice(PENDING.length), position: place });
        });
        return add.length > 0 ? tr.setMeta(PLACES, { add }) : null;
    },
    props: {
        decorations: state => DecorationSet.create(state.doc, PLACES.getState(state).map(({ key, position }) => Decoration.widget(position, placeholder, { key, side: -1 }))),
    },
    view: () => ({
        update({ state }, before) {
            const known = new Set(PLACES.getState(before).map(({ key }) => key));
            const arrived = PLACES.getState(state).filter(({ key, isMarked }) => !isMarked && !known.has(key));
            if (arrived.length > 0)
                onArrived(arrived.map(({ key }) => key));
        },
    }),
}));

/** Marks the cursor as the place of the files with keys. */
export function markPlaces(view, keys) {
    const { tr } = view.state;
    if (!tr.selection.empty)
        tr.deleteSelection();

    const position = tr.selection.from;
    view.dispatch(tr.setMeta(PLACES, { add: keys.map(key => ({ key, position, isMarked: true })) }));
}

/** Puts pieces, or nothing, in the place of the file with key; false when it has none. */
export function fillPlace(view, key, pieces) {
    const { schema, tr } = view.state;
    const place = PLACES.getState(view.state).find(known => known.key === key);
    if (!place)
        return false;

    tr.setMeta(PLACES, { remove: key });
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

function placeholder() {
    const dom = document.createElement("span");
    dom.className = "editor-upload loading loading-spinner loading-xs";
    return dom;
}
