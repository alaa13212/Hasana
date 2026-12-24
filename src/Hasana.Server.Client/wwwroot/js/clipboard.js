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
