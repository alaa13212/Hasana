/** How far the page's buttons for a table may stand out of the text box. */
const OVERHANG_PX = 16;

/** Tells listener about the table the cursor is in, and keeps the page's element with toolsId on that table. */
export class TableTools {
    #toolsId;
    #listener;
    #table = null;
    #rights = null;
    #following = null;

    constructor(toolsId, listener) {
        this.#toolsId = toolsId;
        this.#listener = listener;
    }

    /** Shows the tools for table, which has the element dom and tells which of its rows and columns can go; null for no table. */
    show(table) {
        const { dom = null, ...rights } = table ?? {};
        if (dom !== this.#table) {
            this.#table = dom;
            this.#follow();
        }

        const told = table ? JSON.stringify(rights) : null;
        if (this.#rights !== told) {
            this.#rights = told;
            this.#listener.invokeMethodAsync("TableAsync", table ? rights : null);
        }

        this.#place();
    }

    remove() {
        this.#following?.abort();
    }

    #follow() {
        this.#following?.abort();
        if (!this.#table)
            return;

        this.#following = new AbortController();
        const { signal } = this.#following;
        const move = () => this.#place();
        const resizing = new ResizeObserver(move);
        const text = this.#table.closest(".editor-text");
        for (const element of [this.#table, text])
            resizing.observe(element);

        text.addEventListener("scroll", move, { capture: true, passive: true, signal });
        signal.addEventListener("abort", () => resizing.disconnect());
    }

    /** Lays the tools over the cells that show, cut off where the text box ends, in the direction of the table. */
    #place() {
        const tools = document.getElementById(this.#toolsId);
        if (!tools || !this.#table?.isConnected)
            return;

        const { rows } = this.#table;
        const first = rows[0].cells[0].getBoundingClientRect();
        const last = rows[0].cells[rows[0].cells.length - 1].getBoundingClientRect();
        const table = this.#table.getBoundingClientRect();
        const text = this.#table.closest(".editor-text").getBoundingClientRect();
        const around = tools.parentElement.getBoundingClientRect();
        const left = Math.max(table.left, Math.min(first.left, last.left));
        const right = Math.min(table.right, Math.max(first.right, last.right));
        const bottom = rows[rows.length - 1].getBoundingClientRect().bottom;
        tools.dir = getComputedStyle(this.#table).direction;
        Object.assign(tools.style, {
            left: `${left - around.left}px`,
            top: `${first.top - around.top}px`,
            width: `${right - left}px`,
            height: `${bottom - first.top}px`,
            clipPath: `inset(${text.top - first.top - OVERHANG_PX}px ${right - text.right - OVERHANG_PX}px ${bottom - text.bottom - OVERHANG_PX}px ${text.left - left - OVERHANG_PX}px)`,
        });
        tools.style.setProperty("--first-row", `${first.height}px`);
        tools.style.setProperty("--first-column", `${Math.min(first.width, right - left)}px`);
    }
}
