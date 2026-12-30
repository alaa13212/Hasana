import { closeHistory } from "@milkdown/kit/prose/history";
import { Fragment, Slice } from "@milkdown/kit/prose/model";
import { CellSelection, isInTable, selectedRect } from "@milkdown/kit/prose/tables";
import { paragraphsOf } from "./formats.js";
import { LINKED, isInCode } from "./links.js";

const INSERT_KEY_CODE = 45;
/** What a text without any formatting is made of. */
const UNFORMATTED = ["paragraph", "text", "hardbreak"];
const LINE_BREAKS = /\s*\n\s*/g;

/** Whether the paste under way takes only the words, as Ctrl+Shift+V does. */
export function isWordsAlone({ input }) {
    return input.shiftKey && input.lastKeyCode !== INSERT_KEY_CODE;
}

/**
 * Pastes text: in code as it is, elsewhere a paragraph for each line, or one line in a table. What it says as Markdown takes its place, in a step of
 * its own that Undo takes back alone, and the addresses in it become links, unless isLiteral. parse reads Markdown, and link answers a slice with
 * links of its addresses, as it reads at the cursor of a state.
 */
export function pasteText(view, text, { parse, link, isLiteral }) {
    const { state } = view;
    const words = text.replace(/\r\n?/g, "\n").replace(/^\n+|\s+$/g, "");
    if (isInCode(state)) {
        view.dispatch(state.tr.insertText(state.selection.$from.parent.type.spec.code ? words : words.replace(LINE_BREAKS, " ")).scrollIntoView());
        return;
    }

    const isCell = isInTable(state);
    const typed = isCell ? words.replace(LINE_BREAKS, " ") : words.replace(/\n{2,}/g, "\n");
    const formatted = isLiteral ? null : formattedOf(parse(isCell ? typed : words), isCell);
    const plain = new Slice(Fragment.from(paragraphsOf(state.schema, typed)), 1, 1);
    const change = closeHistory(state.tr).replaceSelection(isLiteral || formatted ? plain : link(plain, state));
    view.dispatch(change.setMeta(LINKED, true).scrollIntoView());
    if (!formatted)
        return;

    const start = change.mapping.map(state.selection.from, -1);
    const next = closeHistory(view.state.tr).replaceRange(start, view.state.selection.to, link(formatted, state));
    view.dispatch(next.setMeta(LINKED, true).scrollIntoView());
}

/** The blocks of slice one after another in one line when the cursor is in the cell of a table; elsewhere slice as it is. */
export function forCell(state, slice) {
    return isInCell(state) ? new Slice(Fragment.from(lineOf(slice.content, state.schema)), 0, 0) : slice;
}

/** The rows of the table that slice holds, with headings only where they land in the first row, when the cursor is in a table; elsewhere slice as it is. */
export function forTable(state, slice) {
    const rows = isInTable(state) ? rowsOf(slice.content) : [];
    if (rows.length === 0)
        return slice;

    if (rows.length === 2 && rows[1].every(cell => cell.textContent === ""))
        rows.pop();

    const { nodes } = state.schema;
    const { top } = selectedRect(state);
    return new Slice(Fragment.from(rows.map((cells, index) => {
        const [row, type] = top + index === 0 ? [nodes.table_header_row, nodes.table_header] : [nodes.table_row, nodes.table_cell];
        return row.create(null, cells.map(cell => type.create(cell.attrs, cell.content)));
    })), 0, 0);
}

function rowsOf(content) {
    const rows = [];
    content.forEach(({ type, content }) => {
        if (type.spec.tableRole === "table")
            rows.push(...rowsOf(content));
        else if (type.spec.tableRole === "row")
            rows.push([...content.content]);
    });
    return rows;
}

/** Pastes slice in one line into the cell of a table; false when the cursor is in none. */
export function pasteInCell(view, slice) {
    const { state } = view;
    if (!isInCell(state))
        return false;

    view.dispatch(state.tr.replaceSelection(forCell(state, slice)).setMeta(LINKED, true).scrollIntoView());
    return true;
}

function isInCell(state) {
    return isInTable(state) && !(state.selection instanceof CellSelection);
}

/** What Markdown read as doc says; null when it is only words, or more than one line for a cell. */
function formattedOf(doc, isCell) {
    let isFormatted = false;
    doc.descendants(node => {
        isFormatted ||= node.marks.length > 0 || !UNFORMATTED.includes(node.type.name);
    });
    const { content } = doc;
    if (!isFormatted || (isCell && !(content.childCount === 1 && content.firstChild.type.name === "paragraph")))
        return null;

    return new Slice(content, openingOf(content.firstChild), openingOf(content.lastChild));
}

function openingOf(block) {
    return block.type.name === "paragraph" ? 1 : 0;
}

/** The inline pieces of content, with a space between its blocks and in place of each line break. */
function lineOf(content, schema) {
    const pieces = [];
    content.forEach(node => {
        if (node.isText)
            pieces.push(schema.text(node.text.replace(LINE_BREAKS, " "), node.marks));
        else if (node.type.name === "hardbreak")
            pieces.push(schema.text(" "));
        else if (node.isInline)
            pieces.push(node);
        else {
            const line = lineOf(node.content, schema);
            if (pieces.length > 0 && line.length > 0)
                pieces.push(schema.text(" "));

            pieces.push(...line);
        }
    });
    return pieces;
}
