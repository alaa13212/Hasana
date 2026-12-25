/** Puts the links on the clipboard, one a line: as links where those can be pasted, and otherwise as each name with its address after it. */
export async function copyLinks(links) {
    const lines = links.map(({ name, address }) => {
        const link = document.createElement("a");
        link.href = address;
        link.textContent = name;
        const line = document.createElement("div");
        line.append(link);
        return line.outerHTML;
    });
    const words = links.map(({ name, address }) => `${name} ${address}`);
    await navigator.clipboard.write([new ClipboardItem({
        "text/html": new Blob([lines.join("")], { type: "text/html" }),
        "text/plain": new Blob([words.join("\n")], { type: "text/plain" })
    })]);
}

/**
 * Tells the listener whenever several lines are pasted into the one-line text box with this id, with all the box then says and the lines kept apart.
 * The box shows them joined by spaces, as one change the browser can undo. Returns null when there is no such box.
 */
export function watchLines(id, listener) {
    const box = document.getElementById(id);
    if (!box)
        return null;

    box.addEventListener("paste", paste);
    return {
        remove() {
            box.removeEventListener("paste", paste);
        }
    };

    function paste(event) {
        const text = event.clipboardData?.getData("text/plain") ?? "";
        const lines = text.split(/\r\n|\r|\n/).map(line => line.trim()).filter(line => line);
        if (lines.length < 2)
            return;

        event.preventDefault();
        const all = box.value.slice(0, box.selectionStart) + text + box.value.slice(box.selectionEnd);
        document.execCommand("insertText", false, lines.join(" "));
        box.dispatchEvent(new Event("change", { bubbles: true }));
        listener.invokeMethodAsync("PastedAsync", all);
    }
}
