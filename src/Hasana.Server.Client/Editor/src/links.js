import { TextSelection } from "@milkdown/kit/prose/state";

/** What the meta of a change says when it set or took away a link, after which the words before the cursor are not linked again. */
export const LINKED = "linked";

/** What the addresses that a link opens match, those of schemes. */
export function openedAddresses(schemes) {
    return new RegExp(`^(?:${schemes.join("|")}):`, "i");
}

/** The text of the paragraph before the cursor, with one letter for each piece in it; null in code and while something is selected. */
export function textBefore(state) {
    const { empty, $from } = state.selection;
    if (!empty || !$from.parent.inlineContent || isInCode(state))
        return null;

    return $from.parent.textBetween(0, $from.parentOffset, null, leaf => leaf.type.name === "hardbreak" ? "\n" : "\ufffc");
}

export function isInCode({ schema, selection, storedMarks }) {
    const { $from } = selection;
    return Boolean($from.parent.type.spec.code || schema.marks.inlineCode.isInSet(storedMarks ?? $from.marks()));
}

/** The link around the cursor or the start of the selection, with where it starts and ends; null when there is none. */
export function linkAt({ schema, selection }) {
    const { $from } = selection;
    const type = schema.marks.link;
    const link = type.isInSet($from.marks()) ?? type.isInSet($from.nodeAfter?.marks ?? []) ?? type.isInSet($from.nodeBefore?.marks ?? []);
    if (!link)
        return null;

    let run = null;
    let found = null;
    $from.parent.forEach((node, offset) => {
        const start = $from.start() + offset;
        run = link.isInSet(node.marks) ? { from: run?.from ?? start, to: start + node.nodeSize } : null;
        if (run && run.from <= $from.pos && run.to >= $from.pos)
            found = run;
    });
    return { ...found, address: link.attrs.href };
}

/**
 * The words the link box shows and what it changes: the link at the cursor or the selection in whole, the words of it without the space around
 * them in inner, and the parts of inner beside its mentions in parts. inner is empty, after the selection, when that holds only mentions.
 */
export function linkTarget(state) {
    const { doc, selection } = state;
    const link = linkAt(state);
    const { from, to } = selection.empty && link ? link : selection;
    let inner = trim(doc, { from, to });
    const parts = [];
    let start = inner.from;
    doc.nodesBetween(inner.from, inner.to, (node, position) => {
        if (node.type.name !== "mention")
            return;

        parts.push({ from: start, to: position });
        start = position + node.nodeSize;
    });
    parts.push({ from: start, to: inner.to });
    const linked = parts.map(part => trim(doc, part)).filter(part => part.to > part.from);
    if (linked.length === 0)
        inner = { from: inner.to, to: inner.to };

    return { whole: { from, to }, inner, parts: linked, words: doc.textBetween(inner.from, inner.to, " "), address: link?.address ?? "" };
}

/**
 * Links the words of linkTarget but not their mentions, or the words in their place, to address; null words keep them, and an empty address
 * takes their link away.
 */
export function setLink(view, { words, address }) {
    const { selection, doc, schema, tr } = view.state;
    const { whole, inner, parts, words: linked } = linkTarget(view.state);
    const type = schema.marks.link;
    const isKept = parts.length > 0 && (words === null || words.trim() === linked.trim());
    const text = isKept ? "" : words || address;
    let { to } = inner;
    let changed = isKept ? parts : [];
    tr.removeMark(whole.from, whole.to, type);
    if (text) {
        const space = parts.length === 0 && doc.resolve(to).nodeBefore?.type.name === "mention" ? " " : "";
        tr.replaceWith(inner.from, to, schema.text(space + text, selection.$from.marks().filter(mark => mark.type !== type)));
        to = inner.from + space.length + text.length;
        changed = [{ from: inner.from + space.length, to }];
    }

    if (address)
        changed.forEach(part => tr.addMark(part.from, part.to, type.create({ href: address })));

    view.dispatch(tr.setSelection(TextSelection.create(tr.doc, to)).removeStoredMark(type).setMeta(LINKED, true).scrollIntoView());
}

/** A range of doc without the space and line breaks at its ends. */
function trim(doc, { from, to }) {
    while (from < to && isSpace(doc, from))
        from++;

    while (to > from && isSpace(doc, to - 1))
        to--;

    return { from, to };
}

function isSpace(doc, position) {
    return doc.textBetween(position, position + 1, " ", leaf => leaf.type.name === "hardbreak" ? "\n" : leaf.type.name).trim() === "";
}
