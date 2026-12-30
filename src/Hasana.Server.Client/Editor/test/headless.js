import { commands, config, editorState, editorStateCtx, init, keymap, parser, parserCtx, pasteRule, remarkCtx, remarkStringifyOptionsCtx, schema, serializer, serializerCtx } from "@milkdown/kit/core";
import { Clock, Container, Ctx } from "@milkdown/kit/ctx";
import { history, undo } from "@milkdown/kit/prose/history";
import { TextSelection } from "@milkdown/kit/prose/state";
import { $prose } from "@milkdown/kit/utils";

globalThis.CSSStyleSheet = class {
    replaceSync() {}
};
globalThis.location = { origin: "https://hasana.example" };

const { addressesOf } = await import("../src/addresses.js");
const { formatsOf } = await import("../src/formats.js");
const { hasanaMarkdown, mention, withoutBoxes } = await import("../src/markdown.js");
const { KIT } = await import("../src/kit.js");
const { pasteText } = await import("../src/pasting.js");

/** The editor of a text that says markdown, without a page to show it on; the cursor stands after the words before, or at the start. */
export async function write(markdown, before = "") {
    const addresses = addressesOf({ linkSchemes: ["https", "http", "mailto"], findItem: async () => null });
    const ctx = new Ctx(new Container(), new Clock());
    const plugins = [
        schema, parser, serializer, commands, keymap, pasteRule, editorState, init({ ctx }), config(() => ctx.update(remarkStringifyOptionsCtx, options => ({ ...options, bullet: "-", rule: "-" }))),
        ...KIT, hasanaMarkdown({ mentionKinds: ["person", "task"] }), mention, $prose(() => history()), addresses.plugin,
    ].flat();
    await Promise.all(plugins.map(plugin => plugin(ctx)).map(run => run()));
    const view = {
        state: ctx.get(editorStateCtx),
        input: {},
        isDestroyed: false,
        dispatch: change => {
            view.state = view.state.apply(change);
        },
    };
    view.dispatch(view.state.tr.replaceWith(0, view.state.doc.content.size, ctx.get(parserCtx)(markdown).content).setMeta("addToHistory", false));
    select(before, before);
    const formats = formatsOf(view, ctx);
    const parse = text => withoutBoxes(ctx.get(parserCtx)(text), { tree: ctx.get(remarkCtx).parse(text), markdown: text });
    return {
        select,
        press: name => formats[name].run(),
        paste: (text, isLiteral = false) => pasteText(view, text, { parse, link: addresses.linkPasted, isLiteral }),
        type: text => addresses.plugin.plugin().props.handleTextInput(view, view.state.selection.from, view.state.selection.to, text),
        undo: () => undo(view.state, view.dispatch),
        markdown: () => ctx.get(serializerCtx)(view.state.doc).trim(),
    };

    /** Selects from the end of the words start to the end of the words end. */
    function select(start, end) {
        view.dispatch(view.state.tr.setSelection(TextSelection.create(view.state.doc, placeAfter(start), placeAfter(end))));
    }

    function placeAfter(words) {
        let place = null;
        view.state.doc.descendants((node, position) => {
            const index = node.isTextblock && place === null ? node.textContent.indexOf(words) : -1;
            if (index >= 0)
                place = position + 1 + index + words.length;
        });
        return place;
    }
}
