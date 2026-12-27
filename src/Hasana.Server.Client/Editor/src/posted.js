import { DOMSerializer } from "@milkdown/kit/prose/model";

const KIND = /^hasana:([a-z]+)\//i;
const FILE_ID = /^hasana:attachment\/(\d+)/i;

/** The HTML that a page shows for the text of state before the server has answered with its own; files are read from filePath. */
export function postedHtml({ doc, schema }, { filePath }) {
    const shown = document.implementation.createHTMLDocument("").createElement("div");
    shown.append(DOMSerializer.fromSchema(schema).serializeFragment(doc.content, { document: shown.ownerDocument }));
    shown.querySelectorAll("[data-mention]").forEach(mention => {
        const { mention: address, name } = mention.dataset;
        const kind = KIND.exec(address)?.[1].toLowerCase() ?? "";
        mention.removeAttribute("data-mention");
        mention.removeAttribute("data-name");
        mention.className = "mention";
        mention.dataset.kind = kind;
        mention.dir = "auto";
        mention.textContent = kind === "person" ? name.replace(/^@/, "") : name;
    });
    shown.querySelectorAll("img[data-address]").forEach(picture => {
        const id = FILE_ID.exec(picture.dataset.address)?.[1];
        if (id)
            picture.src = filePath + id;
    });
    for (const edge of ["firstChild", "lastChild"]) {
        while (isEmptyLine(shown[edge]))
            shown[edge].remove();

        while (shown[edge]?.[edge]?.nodeName === "BR")
            shown[edge][edge].remove();
    }

    shown.querySelectorAll(":scope > *").forEach(block => block.dir = "auto");
    return shown.innerHTML;
}

/** Whether block is a line with nothing on it, which Hasana cuts from the start and the end of a comment. */
function isEmptyLine(block) {
    return block?.tagName === "P" && block.textContent.trim() === "" && !block.querySelector("img");
}
