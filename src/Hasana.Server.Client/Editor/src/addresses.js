import { Plugin, PluginKey } from "@milkdown/kit/prose/state";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose } from "@milkdown/kit/utils";
import { LINKED, isInCode, setLink, textBefore } from "./links.js";
import { isWordsAlone } from "./pasting.js";

const TYPED = new PluginKey("addresses");
/** What ends a sentence or closes a bracket after an address. */
const ENDS = /[.,;:!?'"»\])}،؛؟…]$/u;
const BRACKETS = { ")": "(", "]": "[", "}": "{" };

/**
 * The plugin that makes links of the addresses of linkSchemes a person pastes or types, and linkTyped(view), which does so for the one just typed
 * when they leave it. findItem answers what a mention of the item at an address of this site
 * needs, its words and address, or nothing when the address is not an item's or the person may not read it.
 */
export function addressesOf({ linkSchemes, findItem }) {
    const start = `(?:(?:${linkSchemes.join("|")}):|www\\.)`;
    const alone = new RegExp(`^${start}\\S+$`, "iu");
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
                    return text === text.trim() && from === view.state.selection.from && to === view.state.selection.to && paste(view, text);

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
    return { plugin, linkTyped };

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
