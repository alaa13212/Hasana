import { Editor, documentSerializerCtx, editorViewCtx, editorViewOptionsCtx, markdownSourceKey, parserCtx, preserveSourceCtx, remarkCtx, remarkStringifyOptionsCtx, rootCtx, serializerCtx, sourceParserCtx } from "@milkdown/kit/core";
import { gapCursorPlugin } from "@milkdown/kit/plugin/cursor";
import { history } from "@milkdown/kit/plugin/history";
import * as commonmark from "@milkdown/kit/preset/commonmark";
import * as gfm from "@milkdown/kit/preset/gfm";
import { toggleMark } from "@milkdown/kit/prose/commands";
import { keydownHandler } from "@milkdown/kit/prose/keymap";
import { Fragment, Slice } from "@milkdown/kit/prose/model";
import { Plugin, Selection, TextSelection } from "@milkdown/kit/prose/state";
import { isInTable } from "@milkdown/kit/prose/tables";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose, replaceAll } from "@milkdown/kit/utils";
import { directions, isBlank } from "./directions.js";
import { formatsOf, linkAt } from "./formats.js";
import { cells, codeView, hasanaMarkdown, heading, link, meansTheSame, mention, mentionView, picture, pictureView } from "./markdown.js";

const PIECES = ["mention", "image"];
const LEFT_OUT = new Set([
    commonmark.remarkPreserveEmptyLinePlugin, commonmark.syncHeadingIdPlugin, gfm.remarkGFMPlugin, gfm.extendListItemSchemaForTask, gfm.footnoteDefinitionSchema, gfm.footnoteReferenceSchema,
].flat());
const KIT = [
    commonmark.schema, commonmark.commands, commonmark.keymap, commonmark.plugins, gfm.schema, gfm.commands, gfm.keymap, gfm.plugins, gfm.pasteRules,
].flat().filter(part => !LEFT_OUT.has(part));

/**
 * Writes Rich text in root, which shows formatted what the Markdown says. settings hold the attributes of its text box, what an empty one shows,
 * whether it can be typed in, where files are read from and the words of the editor; onChange runs after each change of the text and onSelect after
 * each move of the cursor.
 */
export async function createEditor(root, { attributes, placeholder, isEditable, onChange, onSelect, ...settings }) {
    const behaviour = $prose(() => new Plugin({
        props: {
            decorations: ({ doc }) => isBlank(doc) ? DecorationSet.create(doc, [Decoration.node(0, doc.content.size, { class: "is-empty", "data-placeholder": placeholder })]) : null,
            transformPastedHTML: linkPictures,
            handleKeyDown: keydownHandler({
                "Mod-Shift-x": (state, dispatch) => toggleMark(state.schema.marks.strike_through)(state, dispatch),
                "Shift-Enter": isInTable,
                Backspace: deletePiece,
            }),
            handleDOMEvents: { beforeinput: deletePieceBefore },
        },
        view: () => ({
            update(view, before) {
                if (!view.state.doc.eq(before.doc))
                    onChange();

                onSelect();
            },
        }),
    }));
    const editor = await Editor.make()
        .config(ctx => {
            ctx.set(rootCtx, root);
            ctx.set(preserveSourceCtx, true);
            ctx.update(remarkStringifyOptionsCtx, options => ({ ...options, bullet: "-", rule: "-" }));
            ctx.set(editorViewOptionsCtx, { attributes, editable: isEditable });
        })
        .use(KIT).use([hasanaMarkdown, mention, mentionView, heading, link, picture, cells, pictureView(settings), codeView(settings), directions, history, gapCursorPlugin, behaviour].flat())
        .create();
    const { ctx } = editor;
    const view = ctx.get(editorViewCtx);
    const formats = formatsOf(view, ctx);

    /** Whether the editor gives back all that markdown says. */
    function keeps(markdown) {
        try {
            const { doc } = ctx.get(sourceParserCtx)(markdown);
            doc.check();
            return meansTheSame(ctx.get(remarkCtx), markdown, ctx.get(serializerCtx)(doc));
        } catch {
            return false;
        }
    }

    /** Puts Markdown in place of the selection, inside its paragraph when it is one, after a space when it would run into a word. */
    function insert(markdown) {
        const { state } = view;
        const { $from } = state.selection;
        const { content } = ctx.get(parserCtx)(markdown);
        const isLine = content.childCount === 1 && content.firstChild.type.name === "paragraph";
        const before = $from.parent.textBetween(0, $from.parentOffset, null, "￼");
        const change = state.tr.replaceSelection(isLine ? new Slice(content, 1, 1) : new Slice(content, 0, 0));
        if (isLine && /\S$/.test(before))
            change.insertText(" ", state.selection.from);

        if (isLine && /\s$/.test(markdown))
            change.insertText(" ");

        view.dispatch(change.scrollIntoView());
    }

    /** Puts words as they are, with no meaning for their marks, in the empty text. */
    function type(words) {
        const { schema, tr } = view.state;
        const lines = words.split("\n").map(line => schema.nodes.paragraph.create(null, line ? schema.text(line) : null));
        tr.replaceWith(0, tr.doc.content.size, Fragment.from(lines));
        view.dispatch(tr.setSelection(Selection.atEnd(tr.doc)));
    }

    /** The words and address of the link at the cursor, or the selected words and no address. */
    function readLink() {
        const { selection, doc } = view.state;
        const link = selection.empty ? linkAt(view.state) : null;
        const { from, to } = link ?? selection;
        return { words: doc.textBetween(from, to, " "), address: link?.address ?? linkAt(view.state)?.address ?? "" };
    }

    /** Links the words of readLink, or the words in their place, to address; an empty address takes their link away. */
    function setLink({ words, address }) {
        const { selection, doc, schema, tr } = view.state;
        const link = selection.empty ? linkAt(view.state) : null;
        const { from, to } = link ?? selection;
        const type = schema.marks.link;
        const isKept = to > from && words === doc.textBetween(from, to, " ");
        let end = to;
        if (isKept)
            tr.removeMark(from, to, type);
        else if (words || address) {
            tr.replaceWith(from, to, schema.text(words || address, selection.$from.marks().filter(mark => mark.type !== type)));
            end = from + (words || address).length;
        }

        if (address)
            tr.addMark(from, end, type.create({ href: address }));

        view.dispatch(tr.setSelection(TextSelection.create(tr.doc, end)).removeStoredMark(type).scrollIntoView());
    }

    /** The text as Markdown: what was not edited as it came, and no new line added after its end. */
    function markdown() {
        const source = markdownSourceKey.getState(view.state);
        const text = isBlank(view.state.doc) ? "" : ctx.get(documentSerializerCtx)(view.state.doc, source);
        return source?.current?.source.endsWith("\n") ? text : text.replace(/\n$/, "");
    }

    /** Moves the cursor to the text shown at a point of the window. */
    function pointAt({ x, y }) {
        const place = view.posAtCoords({ left: x, top: y });
        if (place)
            view.dispatch(view.state.tr.setSelection(Selection.near(view.state.doc.resolve(place.pos))));
    }

    return {
        dom: view.dom,
        keeps,
        insert,
        type,
        readLink,
        setLink,
        pointAt,
        markdown,
        show: markdown => replaceAll(markdown, true)(ctx),
        focus: () => view.focus(),
        refresh: () => view.updateState(view.state),
        run: name => formats[name].run(),
        isOn: name => formats[name].isOn(),
        destroy: () => editor.destroy(),
    };
}

/** Takes out the mention or picture right before the cursor, whole. */
function deletePiece(state, dispatch) {
    const { empty, $from } = state.selection;
    if (!empty || !PIECES.includes($from.nodeBefore?.type.name))
        return false;

    dispatch(state.tr.delete($from.pos - $from.nodeBefore.nodeSize, $from.pos).scrollIntoView());
    return true;
}

/** Does what deletePiece does for a phone's keyboard, which sends no key. */
function deletePieceBefore(view, event) {
    if (event.inputType !== "deleteContentBackward" || !deletePiece(view.state, view.dispatch))
        return false;

    event.preventDefault();
    return true;
}

/** Makes a link of each picture in pasted HTML that is not an attachment, so nothing is read from another site. */
function linkPictures(html) {
    const page = new DOMParser().parseFromString(html, "text/html");
    for (const image of page.querySelectorAll("img:not([data-address])")) {
        const address = image.getAttribute("src") ?? "";
        const link = page.createElement("a");
        link.textContent = image.alt || address;
        link.href = address;
        image.replaceWith(/^https?:/i.test(address) ? link : page.createTextNode(image.alt));
    }

    return page.body.innerHTML;
}
