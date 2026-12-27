import { Editor, documentSerializerCtx, editorViewCtx, editorViewOptionsCtx, markdownSourceKey, parserCtx, preserveSourceCtx, remarkCtx, remarkStringifyOptionsCtx, rootCtx, schemaCtx, serializerCtx, sourceParserCtx } from "@milkdown/kit/core";
import { gapCursorPlugin } from "@milkdown/kit/plugin/cursor";
import { history } from "@milkdown/kit/plugin/history";
import * as commonmark from "@milkdown/kit/preset/commonmark";
import * as gfm from "@milkdown/kit/preset/gfm";
import { toggleMark } from "@milkdown/kit/prose/commands";
import { keydownHandler } from "@milkdown/kit/prose/keymap";
import { undo } from "@milkdown/kit/prose/history";
import { DOMSerializer, Slice } from "@milkdown/kit/prose/model";
import { Plugin, Selection, TextSelection } from "@milkdown/kit/prose/state";
import { isInTable } from "@milkdown/kit/prose/tables";
import { Decoration, DecorationSet } from "@milkdown/kit/prose/view";
import { $prose, replaceAll } from "@milkdown/kit/utils";
import { addressesOf } from "./addresses.js";
import { directions, isBlank } from "./directions.js";
import { formatsOf, paragraphsOf } from "./formats.js";
import { isInCode, linkAt, linkTarget, setLink, textBefore } from "./links.js";
import { cells, codeView, filesOf, hasanaMarkdown, heading, linkView, meansTheSame, mention, mentionView, picture } from "./markdown.js";
import { cleanHtml, markOwn } from "./pastedHtml.js";
import { forCell, forTable, isWordsAlone, pasteInCell, pasteText } from "./pasting.js";
import { deletePiece, deletePieceBefore } from "./pieces.js";
import { postedHtml } from "./posted.js";
import { goBelow, tableAt, tableEditsOf } from "./tables.js";
import { fillPlace, markPlaces, pendingAddressOf, placedKeys, restorePlaces, undoPlaces, uploads } from "./uploads.js";

/** The name of the bar's button that opens the link box. */
const LINK = "link";
const LEFT_OUT = new Set([
    commonmark.remarkPreserveEmptyLinePlugin, commonmark.syncHeadingIdPlugin, commonmark.inlineCodeKeymap, gfm.remarkGFMPlugin, gfm.extendListItemSchemaForTask, gfm.footnoteDefinitionSchema, gfm.footnoteReferenceSchema,
].flat());
const KIT = [
    commonmark.schema, commonmark.commands, commonmark.keymap, commonmark.plugins, gfm.schema, gfm.commands, gfm.keymap, gfm.plugins, gfm.pasteRules,
].flat().filter(part => !LEFT_OUT.has(part));

/**
 * Writes Rich text in root, which shows formatted what the Markdown says. settings hold the attributes of its text box, what an empty one shows,
 * whether it can be typed in, and what EditorSettings has; onChange runs after each change of the text and onSelect after
 * each move of the cursor, onLink with the words and address of a link that was pressed, and onMention with the address of a mention. findItem
 * answers the words and address of a mention of the item at an address of this site, or nothing, and runsIntoWord whether a word put after a text
 * needs a space. onScroll runs after each scroll to the cursor. keepFile keeps the file of a pasted picture and answers its key, onArrived hears the keys of those that stand in the text, and
 * onLeftOut runs for each picture or file that is pasted and does not go in.
 */
export async function createEditor(root, { attributes, placeholder, isEditable, codeLanguage, onChange, onSelect, onLink, runsIntoWord, onScroll, keepFile, onArrived, onLeftOut, ...settings }) {
    const addresses = addressesOf(settings);
    const files = filesOf(settings);
    let arriving = {};
    const behaviour = $prose(ctx => new Plugin({
        appendTransaction: (changes, _, state) => changes.some(change => change.docChanged) ? unwrapPieces(state) : null,
        props: {
            decorations: ({ doc }) => isBlank(doc) ? DecorationSet.create(doc, [Decoration.node(0, doc.content.size, { class: "is-empty", "data-placeholder": placeholder })]) : null,
            clipboardSerializer: copySerializerOf(ctx.get(schemaCtx)),
            transformPastedHTML: clean,
            transformPasted: fitTable,
            handlePaste: paste,
            handleClick: pressLink,
            handleScrollToSelection: tellScroll,
            handleKeyDown: keydownHandler({
                "Mod-e": (state, dispatch) => toggleMark(state.schema.marks.inlineCode)(state, dispatch),
                "Mod-Shift-x": (state, dispatch) => toggleMark(state.schema.marks.strike_through)(state, dispatch),
                Enter: goBelow,
                "Shift-Enter": isInTable,
                Backspace: deletePiece,
                "Mod-z": undoPlaces,
            }),
            handleDOMEvents: {
                beforeinput: (view, event) => pasteTyped(view, event) || deletePieceBefore(view, event),
                paste: (_, { clipboardData }) => noteArrival(clipboardData, true),
                drop: (_, { dataTransfer }) => noteArrival(dataTransfer, false),
            },
        },
        view(view) {
            nameCodeBlocks(view.dom, codeLanguage);
            return {
                update(view, before) {
                    if (!view.state.doc.eq(before.doc)) {
                        nameCodeBlocks(view.dom, codeLanguage);
                        onChange();
                    }

                    onSelect();
                },
            };
        },
    }));
    const editor = await Editor.make()
        .config(ctx => {
            ctx.set(rootCtx, root);
            ctx.set(preserveSourceCtx, true);
            ctx.update(remarkStringifyOptionsCtx, options => ({ ...options, bullet: "-", rule: "-" }));
            ctx.set(editorViewOptionsCtx, { attributes, editable: isEditable });
        })
        .use(KIT).use([hasanaMarkdown(settings), mention, mentionView(settings), heading, linkView(settings), picture, cells, files.view, uploads({ onArrived }), codeView(settings), directions, history, gapCursorPlugin, addresses.plugin, behaviour].flat())
        .create();
    const { ctx } = editor;
    const view = ctx.get(editorViewCtx);
    const formats = { ...formatsOf(view, ctx), ...tableEditsOf(view), undo: { run: () => undoPlaces(view.state, view.dispatch) || undo(view.state, view.dispatch) } };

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

    /** Runs onScroll once the editor has scrolled to the cursor. */
    function tellScroll(view) {
        queueMicrotask(() => {
            if (!view.isDestroyed)
                onScroll();
        });
        return false;
    }

    function noteArrival(transfer, isPasted) {
        arriving = { isPasted, rtf: transfer?.getData("text/rtf") ?? "" };
        return false;
    }

    /** The HTML pasted or dropped, with only what the text can say. */
    function clean(html) {
        const cleaned = cleanHtml(html, { ...settings, rtf: arriving.rtf, keepPicture: file => pendingAddressOf(keepFile(file)), leaveOut: onLeftOut });
        Object.assign(arriving, { isFormatted: cleaned.isFormatted, isTable: cleaned.isTable });
        return cleaned.html;
    }

    /** What is pasted, in the shape that the table under the cursor takes. */
    function fitTable(slice, view) {
        if (!arriving.isPasted)
            return slice;

        return arriving.isTable ? forTable(view.state, slice) : forCell(view.state, slice);
    }

    /** Pastes what is on the clipboard as text where it is only words, code or a line of a table; the editor pastes the rest. */
    function paste(view, { clipboardData }, slice) {
        const text = clipboardData?.getData("text/plain") ?? "";
        const isLiteral = isWordsAlone(view);
        if (text && (isLiteral || isInCode(view.state) || !clipboardData.getData("text/html") || !arriving.isFormatted)) {
            pasteText(view, text, { parse: ctx.get(parserCtx), isLiteral });
            return true;
        }

        return pasteInCell(view, slice);
    }

    /** Pastes several lines that arrive at once as typed text, as a phone's keyboard gives its clipboard. */
    function pasteTyped(view, event) {
        if (event.inputType !== "insertText" || !/\S[^]*\n[^]*\S/.test(event.data ?? ""))
            return false;

        event.preventDefault();
        pasteText(view, event.data, { parse: ctx.get(parserCtx), isLiteral: false });
        return true;
    }

    /** Shows the selected picture in size. */
    function setPictureSize(size) {
        const { selection, tr } = view.state;
        if (files.sizeOf(selection.node))
            view.dispatch(tr.setNodeAttribute(selection.from, "src", files.addressIn(selection.node.attrs.src, size)));
    }

    /** Puts what Markdown says in one line, or nothing, in the place marked for the file with key; false when it has none. */
    function fill(key, markdown) {
        return fillPlace(view, key, markdown ? ctx.get(parserCtx)(markdown).firstChild.content : null);
    }

    /** Takes the file at address out of the text, in a change that Undo leaves alone. */
    function removeFile(address) {
        const { tr, doc } = view.state;
        doc.descendants(({ attrs, nodeSize }, position) => {
            if ([attrs.src, attrs.address].some(known => known?.split("?")[0] === address))
                tr.delete(tr.mapping.map(position), tr.mapping.map(position + nodeSize));
        });
        view.dispatch(tr.setMeta("addToHistory", false));
    }

    /** Puts Markdown in place of the selection, inside its paragraph when it is one, after a space when it would run into a word. */
    function insert(markdown) {
        const { state } = view;
        const { $from, $to } = state.selection;
        const { content } = ctx.get(parserCtx)(markdown);
        const isLine = content.childCount === 1 && content.firstChild.type.name === "paragraph";
        const before = $from.parent.textBetween(0, $from.parentOffset, null, "￼");
        const change = state.tr.replaceSelection(isLine ? new Slice(content, 1, 1) : new Slice(content, 0, 0));
        if (isLine && runsIntoWord(before))
            change.insertText(" ", state.selection.from);

        const isSpaced = /^\s/.test($to.parent.textBetween($to.parentOffset, $to.parent.content.size, null, "\ufffc"));
        if (isLine && /\s$/.test(markdown) && !isSpaced)
            change.insertText(" ");

        view.dispatch(change.scrollIntoView());
    }

    /** Puts words as they are, with no meaning for their marks, in the empty text, and selects those from start to end. */
    function type(words, start, end) {
        const { schema, tr } = view.state;
        const placeOf = index => index + words.slice(0, index).split("\n").length;
        tr.replaceWith(0, tr.doc.content.size, paragraphsOf(schema, words));
        view.dispatch(tr.setSelection(TextSelection.create(tr.doc, placeOf(start), placeOf(end))));
    }

    /** The words and address of the link at the cursor, or the selected words and the address they start with, if any. */
    function readLink() {
        const { words, address } = linkTarget(view.state);
        return { words, address };
    }

    /** Opens a link pressed with Ctrl, or Cmd on a Mac, and tells onLink of one pressed without. */
    function pressLink(view, position, event) {
        const pressed = event.button === 0 && event.target.closest?.("a");
        if (!pressed)
            return false;

        if (event.ctrlKey || event.metaKey) {
            if (pressed.href)
                window.open(pressed.href, "_blank", "noopener");

            return true;
        }

        view.dispatch(view.state.tr.setSelection(TextSelection.create(view.state.doc, position)));
        onLink(readLink());
        return true;
    }

    /** Puts Markdown, or nothing, in place of the length letters before the cursor. */
    function replaceBefore(length, markdown) {
        const { from } = view.state.selection;
        view.dispatch(view.state.tr.delete(from - length, from));
        if (markdown)
            insert(markdown);
    }

    /** Types sign after what is selected, and after a space when it would run into a word. */
    function typeSign(sign) {
        const { tr, selection: { $to } } = view.state;
        const isInWord = runsIntoWord($to.parent.textBetween(0, $to.parentOffset, null, "\ufffc"));
        view.dispatch(tr.setSelection(TextSelection.create(tr.doc, $to.pos)).insertText(isInWord ? ` ${sign}` : sign).scrollIntoView());
    }

    /** The text as Markdown: what was not edited as it came, and no new line added after its end. */
    function markdown() {
        const source = markdownSourceKey.getState(view.state);
        const text = isBlank(view.state.doc) ? "" : ctx.get(documentSerializerCtx)(view.state.doc, source);
        return source?.current?.source.endsWith("\n") ? text : text.replace(/\n$/, "");
    }

    /** Shows markdown in place of the text, with the cursor of a person who is writing at its end, and there the places of files on their way. */
    function show(markdown) {
        const keys = placedKeys(view);
        const isWriting = view.hasFocus();
        replaceAll(markdown, true)(ctx);
        const { tr } = view.state;
        if (isWriting)
            view.dispatch(tr.setSelection(Selection.atEnd(tr.doc)));

        restorePlaces(view, keys);
    }

    /** The size of the picture that is selected and its place in the text; null for none. */
    function selectedPicture() {
        const { node, from } = view.state.selection;
        const size = files.sizeOf(node);
        return size && { size, place: from };
    }

    /** Where the line length letters before the cursor stands in the window, or the picture that is selected. */
    function caret(length) {
        const { selection } = view.state;
        const picture = files.sizeOf(selection.node) ? view.nodeDOM(selection.from)?.querySelector("img") : null;
        return picture?.getBoundingClientRect() ?? view.coordsAtPos(selection.from - length, 1);
    }

    /** Moves the cursor to the text shown at a point of the window. */
    function pointAt({ x, y }) {
        const place = view.posAtCoords({ left: x, top: y });
        if (place)
            view.dispatch(view.state.tr.setSelection(Selection.near(view.state.doc.resolve(place.pos))));
    }

    /** Puts the cursor after the last word. */
    function goToEnd() {
        view.dispatch(view.state.tr.setSelection(Selection.atEnd(view.state.doc)));
    }

    return {
        dom: view.dom,
        keeps,
        insert,
        type,
        readLink,
        setLink: link => setLink(view, link),
        linkTyped: () => addresses.linkTyped(view),
        linkAddress: () => linkAt(view.state)?.address ?? null,
        beforeCursor: () => textBefore(view.state),
        caret,
        replaceBefore,
        markPlaces: keys => markPlaces(view, keys),
        fill,
        removeFile,
        showsFile: files.isShown,
        selectedPicture,
        setPictureSize,
        typeSign,
        table: () => tableAt(view),
        pointAt,
        goToEnd,
        markdown,
        html: () => postedHtml(view.state, settings),
        show,
        focus: () => view.focus(),
        refresh: () => view.updateState(view.state),
        run: name => formats[name].run(),
        isOn: name => name === LINK ? linkAt(view.state) !== null : formats[name].isOn(),
        destroy: () => editor.destroy(),
    };
}

/** Takes inline code off all that is not text, and links off mentions, which Markdown cannot write; null when there is none. */
function unwrapPieces({ doc, schema, tr }) {
    const { inlineCode, link } = schema.marks;
    doc.descendants((node, position) => {
        if (!node.isInline || node.isText)
            return;

        for (const type of node.type.name === "mention" ? [inlineCode, link] : [inlineCode]) {
            if (type.isInSet(node.marks))
                tr.removeMark(position, position + node.nodeSize, type);
        }
    });
    return tr.docChanged ? tr : null;
}

/** Names the language choice of each code block in dom by its number; name holds {0} for the number. */
function nameCodeBlocks(dom, name) {
    dom.querySelectorAll(".editor-code > select").forEach((choice, index) => choice.ariaLabel = name.replace("{0}", index + 1));
}

function copySerializerOf(schema) {
    const { nodes, marks } = DOMSerializer.fromSchema(schema);
    return new CopySerializer(nodes, marks);
}

/** Writes what is copied from the text as HTML that says where it comes from. */
class CopySerializer extends DOMSerializer {
    serializeFragment(content, options, target) {
        const copied = super.serializeFragment(content, options, target);
        if (!target)
            [...copied.children].forEach(markOwn);

        return copied;
    }
}
