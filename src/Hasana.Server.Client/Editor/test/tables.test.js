import assert from "node:assert/strict";
import { test } from "node:test";
import { Schema } from "@milkdown/kit/prose/model";
import { EditorState, TextSelection } from "@milkdown/kit/prose/state";
import { tableNodes } from "@milkdown/kit/prose/tables";
import { gfmTableFromMarkdown } from "mdast-util-gfm-table";
import { fromMarkdown } from "mdast-util-from-markdown";
import { gfmTable } from "micromark-extension-gfm-table";
import { evenRows, goBelow, tableAt, tableEditsOf } from "../src/tables.js";

const TABLE = tableNodes({ tableGroup: "block", cellContent: "paragraph", cellAttributes: { alignment: { default: null } } });
const SCHEMA = new Schema({
    nodes: {
        doc: { content: "block+" },
        paragraph: { group: "block", content: "text*" },
        text: {},
        ...TABLE,
        table: { ...TABLE.table, content: "table_header_row table_row+" },
        table_header_row: { ...TABLE.table_row, content: "table_header*" },
        table_row: { ...TABLE.table_row, content: "table_cell*" },
    },
});
const EVEN = "| A | B |\n| - | - |\n| 1 | 2 |\n| 3 | 4 |";
const SHORT = "| A | B |\n| - | - |\n| 1 |\n| 4 | 5 |";
const LONG = "| A |\n| - |\n| 1 | 2 |";

test("a row with fewer cells than another gets empty ones, the headings too", () => {
    assert.deepEqual(rowsOf(write(SHORT, "1")), [["A", "B"], ["1", ""], ["4", "5"]]);
    assert.deepEqual(rowsOf(write(LONG, "1")), [["A", ""], ["1", "2"]]);
});

test("the tables inside a quote get even rows too", () => {
    const tree = parse(SHORT.replace(/^/gm, "> "));

    evenRows(tree);

    assert.deepEqual(tree.children[0].children[0].children.map(({ children }) => children.length), [2, 2, 2]);
});

test("Enter goes to the cell below, which may be one its short row did not have", () => {
    const view = write(SHORT, "B");

    goBelow(view.state, view.dispatch);
    assert.deepEqual(cursorOf(view), { row: 1, column: 1, text: "" });

    goBelow(view.state, view.dispatch);
    assert.deepEqual(cursorOf(view), { row: 2, column: 1, text: "5" });
});

test("Enter in the last row goes to the line after the table, and adds one only when there is none", () => {
    const view = write(EVEN, "4");
    for (let time = 0; time < 2; time++) {
        goBelow(view.state, view.dispatch);
        assert.equal(view.state.selection.$from.depth, 1);
        assert.equal(view.state.doc.childCount, 2);
        view.dispatch(view.state.tr.setSelection(TextSelection.create(view.state.doc, placeOf(view.state.doc, "4"))));
    }
});

test("Enter outside a table is left to the editor", () => {
    const state = EditorState.create({ doc: SCHEMA.node("doc", null, [SCHEMA.node("paragraph")]) });

    assert.equal(goBelow(state, assert.fail), false);
});

test("a row can be deleted apart from the headings and the last one under them", () => {
    assert.equal(tableAt(write(EVEN, "A")).canDeleteRow, false);
    assert.equal(tableAt(write(EVEN, "1")).canDeleteRow, true);
    assert.equal(tableAt(write(LONG, "1")).canDeleteRow, false);
});

test("a column can be deleted apart from the last one", () => {
    assert.equal(tableAt(write(EVEN, "1")).canDeleteColumn, true);
    assert.equal(tableAt(write("| A |\n| - |\n| 1 |", "1")).canDeleteColumn, false);
});

test("the headings, the last row and the last column stay when asked to go", () => {
    for (const [markdown, text, name] of [[EVEN, "A", "deleteRow"], [LONG, "1", "deleteRow"], ["| A |\n| - |\n| 1 |", "1", "deleteColumn"]]) {
        const view = write(markdown, text);
        const before = rowsOf(view);

        tableEditsOf(view)[name].run();

        assert.deepEqual(rowsOf(view), before);
    }
});

test("deleting a column under a short row takes that column and leaves the headings of the others", () => {
    const view = write(SHORT, "5");

    tableEditsOf(view).deleteColumn.run();

    assert.deepEqual(rowsOf(view), [["A"], ["1"], ["4"]]);
    assert.deepEqual(cursorOf(view), { row: 2, column: 0, text: "4" });
});

test("deleting a row over or under a short one keeps the cursor in its column", () => {
    const view = write(SHORT, "5");

    tableEditsOf(view).deleteRow.run();

    assert.deepEqual(rowsOf(view), [["A", "B"], ["1", ""]]);
    assert.deepEqual(cursorOf(view), { row: 1, column: 1, text: "" });
});

function parse(markdown) {
    return fromMarkdown(markdown, { extensions: [gfmTable()], mdastExtensions: [gfmTableFromMarkdown()] });
}

/** An editor with only the table markdown says, with the cursor before text. */
function write(markdown, text) {
    const tree = parse(markdown);
    evenRows(tree);
    const cell = isHeading => ({ children }) => SCHEMA.node(isHeading ? "table_header" : "table_cell", null, [SCHEMA.node("paragraph", null, children.map(({ value }) => SCHEMA.text(value)))]);
    const rows = tree.children[0].children.map(({ children }, index) => SCHEMA.node(index === 0 ? "table_header_row" : "table_row", null, children.map(cell(index === 0))));
    const doc = SCHEMA.node("doc", null, [SCHEMA.node("table", null, rows)]);
    const view = {
        state: EditorState.create({ doc, selection: TextSelection.create(doc, placeOf(doc, text)) }),
        dispatch: change => view.state = view.state.apply(change),
        nodeDOM: () => ({ matches: () => true }),
    };
    return view;
}

function placeOf(doc, text) {
    let place;
    doc.descendants((node, position) => {
        if (node.text === text)
            place = position;
    });
    return place;
}

function rowsOf({ state }) {
    return state.doc.firstChild.content.content.map(row => row.content.content.map(cell => cell.textContent));
}

function cursorOf({ state }) {
    const { $from } = state.selection;
    return { row: $from.index(1), column: $from.index(2), text: $from.parent.textContent };
}
