import { Fragment, Slice } from "@milkdown/kit/prose/model";
import { Plugin, PluginKey } from "@milkdown/kit/prose/state";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose } from "@milkdown/kit/utils";
import { LINKED, isInCode, setLink, textBefore } from "./links.js";
import { isWordsAlone } from "./pasting.js";

const TYPED = new PluginKey("addresses");
/** What ends a sentence or closes a bracket after an address. */
const ENDS = /[.,;:!?'"»\])}،؛؟…]$/u;
/** How many characters open, and close, words that are formatted. */
const MARK_LENGTHS = { emphasis: 1, strong: 2, delete: 2 };
const BRACKETS = { ")": "(", "]": "[", "}": "{" };

/**
 * The plugin that makes links of the addresses of linkSchemes a person pastes or types, and linkTyped(view), which does so for the one just typed
 * when they leave it, linkPasted(slice, state), which answers slice with links of the addresses in it, as it reads where state has its cursor, and
 * keepWhole(markdown, tree), which answers Markdown that remark read as tree with the marks inside its addresses as letters.
 * findItem answers what a mention of the item at an address of this site
 * needs, its words and address, or nothing when the address is not an item's or the person may not read it.
 */
export function addressesOf({ linkSchemes, findItem }) {
    const start = `(?:(?:${linkSchemes.join("|")}):|www\\.)`;
    const alone = new RegExp(`^${start}\\S+$`, "iu");
    const each = new RegExp(`(?<![\\p{L}\\p{N}])${start}[^\\s\\ufffc]+`, "giu");
    const last = new RegExp(`(?<![\\p{L}\\p{N}])${start}[^\\s\\ufffc]+$`, "iu");

    const plugin = $prose(() => new Plugin({
        key: TYPED,
        state: {
            init: () => ({ asked: DecorationSet.empty, isTyped: false }),
            apply(change, { asked, isTyped }) {
                const { add, remove } = change.getMeta(TYPED) ?? {};
                let kept = asked.map(change.mapping, change.doc);
                if (add)
                    kept = kept.add(change.doc, [Decoration.inline(add.from, add.to, {}, { add })]);

                return {
                    asked: remove ? kept.remove(remove) : kept,
                    isTyped: change.docChanged ? !change.getMeta(LINKED) && !change.getMeta("history$") : isTyped && !change.selectionSet,
                };
            },
        },
        props: {
            handlePaste: (view, event) => !isWordsAlone(view) && paste(view, event.clipboardData?.getData("text/plain") ?? ""),
            handleTextInput(view, from, to, text) {
                if (text.length > 1)
                    return from === view.state.selection.from && to === view.state.selection.to && (text === text.trim() && paste(view, text) || pasteWords(view, text));

                const typed = text === " " && from === to ? typedAddress(view.state) : null;
                if (!typed)
                    return false;

                const { tr } = view.state;
                link(tr.insertText(text, from, to), typed);
                view.dispatch(tr.scrollIntoView());
                return true;
            },
            handleKeyDown(view, event) {
                if (event.key === "Enter" && !event.isComposing)
                    linkTyped(view);

                return false;
            },
        },
    }));
    return { plugin, linkTyped, linkPasted, keepWhole };

    /** Links the selected words to text, or adds text as a link of its own, when it is one address; false for any other text. */
    function paste(view, text) {
        const words = text.trim();
        const href = alone.test(words) ? addressOf(words) : null;
        const { selection, schema, tr } = view.state;
        if (!href || isInCode(view.state))
            return false;

        if (!selection.empty) {
            setLink(view, { words: null, address: href });
            return true;
        }

        const { link: type } = schema.marks;
        const add = { from: selection.from, to: selection.from + words.length };
        tr.replaceSelectionWith(schema.text(words, [...type.removeFromSet(selection.$from.marks()), type.create({ href })]), false);
        view.dispatch(tr.removeStoredMark(type).setMeta(LINKED, true).setMeta(TYPED, { add }).scrollIntoView());
        mention(view, add, href);
        return true;
    }

    /** Adds text that arrives at once with links of the addresses among its words; false when it has none. */
    function pasteWords(view, text) {
        const { state } = view;
        const typed = new Slice(Fragment.from(state.schema.text(text, state.storedMarks ?? state.selection.$from.marks())), 0, 0);
        const linked = /\S\s+\S/.test(text) && !isInCode(state) ? linkPasted(typed, state) : typed;
        if (linked.content.eq(typed.content))
            return false;

        view.dispatch(state.tr.replaceSelection(linked).setMeta(LINKED, true).scrollIntoView());
        return true;
    }

    function linkPasted(slice, { selection: { $from } }) {
        const isInLine = slice.openStart > 0 || slice.content.firstChild?.isInline;
        const before = isInLine && $from.parent.inlineContent ? wordsOf($from.parent.content.cut(0, $from.parentOffset)) : "";
        return new Slice(linkBlocks(slice.content, before), slice.openStart, slice.openEnd);
    }

    /** The content with links of the addresses in its lines, the first of which stands after the words before. */
    function linkBlocks(content, before) {
        if (content.firstChild?.isInline)
            return linkLine(content, before);

        const blocks = [];
        content.forEach((node, _, index) => blocks.push(node.type.spec.code ? node : node.copy(linkBlocks(node.content, index === 0 ? before : ""))));
        return Fragment.from(blocks);
    }

    function linkLine(line, before) {
        let linked = Fragment.empty;
        let end = 0;
        for (const { 0: word, index } of (before + wordsOf(line)).matchAll(each)) {
            const text = withoutEnd(word);
            const from = index - before.length;
            const href = from >= 0 && alone.test(text) ? addressOf(text) : null;
            if (!href)
                continue;

            const words = line.cut(from, from + text.length).content;
            const { link: type, inlineCode } = words[0].type.schema.marks;
            if (words.some(({ marks }) => type.isInSet(marks) || inlineCode.isInSet(marks)))
                continue;

            linked = linked.append(line.cut(end, from)).append(Fragment.from(words.map(node => node.mark(type.create({ href }).addToSet(node.marks)))));
            end = from + text.length;
        }

        return linked.append(line.cut(end));
    }

    function keepWhole(markdown, tree) {
        const runs = [...markdown.matchAll(each)].map(({ 0: word, index }) => ({ from: index, to: index + withoutEnd(word).length }));
        const marks = runs.length > 0 ? marksInside(tree, runs) : [];
        return marks.sort((one, other) => other - one).reduce((text, place) => `${text.slice(0, place)}\\${text.slice(place)}`, markdown);
    }

    /** Puts a mention in place of the pasted link add once it is known to name an item of this site, unless it was changed by then. */
    async function mention(view, add, href) {
        const item = new URL(href).origin === location.origin ? await findItem(href) : null;
        if (view.isDestroyed)
            return;

        const { doc, schema, tr } = view.state;
        const found = TYPED.getState(view.state).asked.find(undefined, undefined, spec => spec.add === add);
        tr.setMeta(TYPED, { remove: found }).setMeta(LINKED, true);
        const [place] = found;
        if (item && place && place.to - place.from === add.to - add.from && doc.rangeHasMark(place.from, place.to, schema.marks.link))
            tr.replaceWith(place.from, place.to, schema.nodes.mention.create({ address: item.address, name: item.words }));

        view.dispatch(tr);
    }

    /** Makes a link of the address the person has just typed, if any. */
    function linkTyped(view) {
        const typed = typedAddress(view.state);
        if (typed)
            view.dispatch(link(view.state.tr, typed));
    }

    /** The address that was typed right before the cursor and is no link yet, with where it stands; null for none. */
    function typedAddress(state) {
        const word = TYPED.getState(state).isTyped ? last.exec(textBefore(state) ?? "") : null;
        if (!word)
            return null;

        const text = withoutEnd(word[0]);
        const from = state.selection.from - word[0].length;
        const to = from + text.length;
        const href = alone.test(text) ? addressOf(text) : null;
        return href && !state.doc.rangeHasMark(from, to, state.schema.marks.link) ? { from, to, href } : null;
    }

    function link(change, { from, to, href }) {
        const type = change.doc.type.schema.marks.link;
        return change.addMark(from, to, type.create({ href })).removeStoredMark(type).setMeta(LINKED, true);
    }
}

/** Where the marks stand that open bold, italic or struck words inside the addresses of runs in the plain text under node, and those that close them. */
function marksInside(node, runs) {
    if (node.type === "link")
        return [];

    const children = node.children ?? [];
    return children.flatMap((child, index) => {
        const run = runs.findLast(({ from }) => from < child.position.start.offset);
        const isInside = run && child.position.start.offset < run.to
            && children.slice(0, index).some(({ type, position: { start, end } }) => type === "text" && start.offset <= run.from && run.from < end.offset);
        return isInside ? marksOf(child) : marksInside(child, runs);
    });
}

/** Where the marks of node and of the nodes in it stand. */
function marksOf({ type, position: { start, end }, children = [] }) {
    const places = Array.from({ length: MARK_LENGTHS[type] ?? 0 }, (_, index) => [start.offset + index, end.offset - index - 1]).flat();
    return [...places, ...children.flatMap(marksOf)];
}

/** The text of a line, with one letter for each piece in it. */
function wordsOf(line) {
    return line.textBetween(0, line.size, null, "\ufffc");
}

/** The address a link to words opens; null when no page can stand at it. */
function addressOf(words) {
    const address = /^www\./i.test(words) ? `https://${words}` : words;
    return URL.canParse(address) ? address : null;
}

/** An address without what belongs to the sentence around it: marks after it, and brackets it did not open. */
function withoutEnd(text) {
    while (ENDS.test(text)) {
        const open = BRACKETS[text.at(-1)];
        if (open && text.split(open).length >= text.split(text.at(-1)).length)
            break;

        text = text.slice(0, -1);
    }

    return text;
}
