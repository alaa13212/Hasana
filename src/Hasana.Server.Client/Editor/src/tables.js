import { Selection } from "@milkdown/kit/prose/state";
import { deleteColumn, deleteRow, deleteTable, isInTable, selectedRect, TableMap } from "@milkdown/kit/prose/tables";

const COLUMNS = 2;
const ROWS = 2;

/** An empty table: a row of headings and rows under it. */
export function emptyTable({ nodes }) {
    const cells = type => Array.from({ length: COLUMNS }, () => type.createAndFill());
    const rows = Array.from({ length: ROWS }, () => nodes.table_row.create(null, cells(nodes.table_cell)));
    return nodes.table.create(null, [nodes.table_header_row.create(null, cells(nodes.table_header)), ...rows]);
}

/** Gives every row of the tables in tree, a text read as Markdown, as many cells as the longest row of its table. */
export function evenRows(tree) {
    if (tree.type === "table") {
        const width = Math.max(...tree.children.map(({ children }) => children.length));
        tree.align = Array.from({ length: width }, (_, column) => tree.align?.[column] ?? null);
        for (const { children } of tree.children) {
            while (children.length < width)
                children.push({ type: "tableCell", children: [] });
        }
    }

    tree.children?.forEach(evenRows);
}

/** What each table button does to the table the cursor is in, by the button's name. */
export function tableEditsOf(view) {
    return { addRow: { run: addRow }, addColumn: { run: addColumn }, deleteRow: { run: removeRow }, deleteColumn: { run: removeColumn }, deleteTable: { run: () => deleteTable(view.state, view.dispatch) } };

    /** Adds a row under the last, with the cursor in its first cell. */
    function addRow() {
        if (!isInTable(view.state))
            return;

        const { tr, schema: { nodes } } = view.state;
        const { table, tableStart } = selectedRect(view.state);
        const cells = table.firstChild.content.content.map(({ attrs }) => nodes.table_cell.createAndFill({ alignment: attrs.alignment }));
        const end = tableStart + table.content.size;
        tr.insert(end, nodes.table_row.create(null, cells));
        view.dispatch(tr.setSelection(Selection.near(tr.doc.resolve(end + 1))).scrollIntoView());
    }

    /** Adds a column after the last, with the cursor in its heading. */
    function addColumn() {
        if (!isInTable(view.state))
            return;

        const { tr, schema: { nodes } } = view.state;
        const { table, tableStart } = selectedRect(view.state);
        table.forEach((row, offset, index) => {
            const cell = index === 0 ? nodes.table_header : nodes.table_cell;
            tr.insert(tr.mapping.map(tableStart + offset + row.nodeSize - 1), cell.createAndFill());
        });
        view.dispatch(tr.setSelection(Selection.near(tr.doc.resolve(tableStart + table.firstChild.nodeSize - 1))).scrollIntoView());
    }

    function removeRow() {
        if (rightsIn(view.state)?.canDeleteRow)
            deleteRow(view.state, keepCursor);
    }

    function removeColumn() {
        if (rightsIn(view.state)?.canDeleteColumn)
            deleteColumn(view.state, keepCursor);
    }

    /** Makes a change that deletes from the table, with the cursor in the cell that comes in place of the deleted one, or in the last before it. */
    function keepCursor(change) {
        const { tableStart, top, left } = selectedRect(view.state);
        const { map, width, height } = TableMap.get(change.doc.nodeAt(tableStart - 1));
        const cell = map[Math.min(top, height - 1) * width + Math.min(left, width - 1)];
        view.dispatch(change.setSelection(Selection.near(change.doc.resolve(tableStart + cell + 1))).scrollIntoView());
    }
}

/** The table the cursor is in, with its element and which of its rows and columns can go: not the headings, and not the last of a kind; null for none. */
export function tableAt(view) {
    const rights = rightsIn(view.state);
    if (!rights)
        return null;

    const dom = view.nodeDOM(selectedRect(view.state).tableStart - 1);
    return { ...rights, dom: dom.matches("table") ? dom : dom.querySelector("table") };
}

function rightsIn(state) {
    if (!isInTable(state))
        return null;

    const { map, top, bottom, left, right } = selectedRect(state);
    return { canDeleteRow: top > 0 && bottom - top < map.height - 1, canDeleteColumn: right - left < map.width };
}

/** Moves the cursor from a cell to the one below, and from the last row to the line after the table, which it adds when there is none. */
export function goBelow(state, dispatch) {
    if (!isInTable(state))
        return false;

    const { map, table, tableStart, left, bottom } = selectedRect(state);
    const { tr } = state;
    const end = tableStart + table.nodeSize - 1;
    const isLeaving = bottom === map.height;
    if (isLeaving && tr.doc.resolve(end).nodeAfter?.type.name !== "paragraph")
        tr.insert(end, state.schema.nodes.paragraph.create());

    const below = isLeaving ? end : tableStart + map.map[bottom * map.width + left];
    dispatch(tr.setSelection(Selection.near(tr.doc.resolve(below + 1))).scrollIntoView());
    return true;
}
