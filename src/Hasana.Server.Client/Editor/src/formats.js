import { commandsCtx } from "@milkdown/kit/core";
import { toggleBlockquoteCommand, toggleBulletListCommand, toggleOrderedListCommand } from "@milkdown/kit/preset/commonmark";
import { setBlockType, toggleMark } from "@milkdown/kit/prose/commands";
import { isInTable } from "@milkdown/kit/prose/tables";
import { Selection } from "@milkdown/kit/prose/state";
import { emptyTable } from "./tables.js";

/** What each button of the bar does to the selected text and whether the selection has it already, by the button's name. */
export function formatsOf(view, ctx) {
    const { nodes, marks } = view.state.schema;
    const call = command => () => ctx.get(commandsCtx).call(command.key);
    const list = command => () => run(toggleList(ctx.get(commandsCtx).get(command.key)()));

    return {
        heading1: heading(1),
        heading2: heading(2),
        heading3: heading(3),
        bold: mark(marks.strong),
        italic: mark(marks.emphasis),
        strikethrough: mark(marks.strike_through),
        bulletList: { run: list(toggleBulletListCommand), isOn: () => isWithin(nodes.bullet_list) },
        orderedList: { run: list(toggleOrderedListCommand), isOn: () => isWithin(nodes.ordered_list) },
        quote: { run: call(toggleBlockquoteCommand), isOn: () => isWithin(nodes.blockquote) },
        code: mark(marks.inlineCode),
        codeBlock: { run: toggleCodeBlock, isOn: () => isWithin(nodes.code_block) },
        table: { run: () => addBlock(emptyTable(view.state.schema)), isOn: () => false },
        divider: { run: () => addBlock(nodes.hr.create()), isOn: () => false },
    };

    function run(command) {
        command(view.state, view.dispatch, view);
    }

    function mark(type) {
        return { run: () => run(toggleMark(type)), isOn: () => hasMark(type) };
    }

    function hasMark(type) {
        const { from, to, empty, $from } = view.state.selection;
        return empty ? Boolean(type.isInSet(view.state.storedMarks ?? $from.marks())) : view.state.doc.rangeHasMark(from, to, type);
    }

    function heading(level) {
        const isOn = () => {
            const { parent } = view.state.selection.$from;
            return parent.type === nodes.heading && parent.attrs.level === level;
        };
        return { run: () => run(isOn() ? setBlockType(nodes.paragraph) : setBlockType(nodes.heading, { level })), isOn };
    }

    function isWithin(type) {
        const { $from } = view.state.selection;
        for (let depth = $from.depth; depth > 0; depth--) {
            if ($from.node(depth).type === type)
                return true;
        }

        return false;
    }

    /** Does what toggle does to the selected lines, once those outside a list are paragraphs, in one change. */
    function toggleList(toggle) {
        return (state, dispatch) => {
            const { $from, $to, from, to } = state.selection;
            if ($from.blockRange($to, node => node.type === nodes.bullet_list || node.type === nodes.ordered_list))
                return toggle(state, dispatch);

            const change = state.tr;
            state.doc.nodesBetween(from, to, (node, position) => {
                if (node.type === nodes.heading)
                    change.setNodeMarkup(position, nodes.paragraph);
            });
            return toggle(state.apply(change), ({ steps }) => {
                steps.forEach(step => change.step(step));
                dispatch(change.scrollIntoView());
            });
        };
    }

    /** Makes the selected paragraphs one code block, or the code block the cursor is in a paragraph for each line. */
    function toggleCodeBlock() {
        const { state } = view;
        const { $from, $to } = state.selection;
        const range = $from.blockRange($to, parent => parent.type.contentMatch.matchType(nodes.code_block) !== null && !parent.type.spec.tableRole);
        if (!range || isInTable(state))
            return;

        const change = state.tr;
        if ($from.parent.type === nodes.code_block) {
            change.replaceWith($from.before(), $from.after(), paragraphsOf(state.schema, $from.parent.textContent)).setSelection(Selection.near(change.doc.resolve($from.start())));
        } else {
            const text = state.doc.textBetween(range.start, range.end, "\n");
            change.replaceRangeWith(range.start, range.end, nodes.code_block.create(null, text ? state.schema.text(text) : null));
            keepLineAfter(change, change.mapping.map(range.end));
            change.setSelection(Selection.near(change.doc.resolve(change.mapping.map(range.start, -1) + 1)));
        }

        view.dispatch(change.scrollIntoView());
    }

    /** Puts block after the paragraph the cursor is in, or in place of an empty one, with the cursor in the first text of block or after it; from a table, puts it after the table. */
    function addBlock(block) {
        const { state } = view;
        const { $from } = state.selection;
        const change = state.tr;
        const isEmpty = $from.parent.type === nodes.paragraph && $from.parent.content.size === 0 && $from.depth === 1;
        const at = isEmpty ? $from.before(1) : $from.after(1);
        change.replaceWith(at, isEmpty ? $from.after(1) : at, block);
        keepLineAfter(change, at + block.nodeSize);
        view.dispatch(change.setSelection(Selection.near(change.doc.resolve(at + 1), 1)).scrollIntoView());
    }

    /** Adds an empty line at position when the text ends there. */
    function keepLineAfter(change, position) {
        const $end = change.doc.resolve(position);
        if (!$end.nodeAfter && $end.depth === 0)
            change.insert(position, nodes.paragraph.create());
    }
}

/** A paragraph for each line of words, as they are. */
export function paragraphsOf(schema, words) {
    return words.split("\n").map(line => schema.nodes.paragraph.create(null, line ? schema.text(line) : null));
}
