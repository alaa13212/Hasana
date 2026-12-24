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
