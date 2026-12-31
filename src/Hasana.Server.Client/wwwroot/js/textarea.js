import { editingOf, editorFor, editorOf } from "./editing.js";
import { replaceText } from "./plainText.js";

export { startEditing } from "./editing.js";

const WRAPS = { bold: "**", italic: "*", strikethrough: "~~", code: "`" };
const HEADING = /^#{1,6} /;
const LINE_STARTS = {
    heading1: { marker: HEADING, prefix: () => "# " },
    heading2: { marker: HEADING, prefix: () => "## " },
    heading3: { marker: HEADING, prefix: () => "### " },
    bulletList: { marker: /^[-*+] /, prefix: () => "- " },
    orderedList: { marker: /^\d+\. /, prefix: (index) => `${index + 1}. ` },
    quote: { marker: /^> ?/, prefix: () => "> " },
};
const DIVIDER = "\n\n---\n\n";
const TABLE = "\n\n|  |  |\n| --- | --- |\n|  |  |\n|  |  |\n\n";

/** Asks again for each file in the text that did not show. */
export function refreshFiles(textArea) {
    editorOf(textArea)?.refreshFiles();
}

/** Takes the file at address out of the text and returns the text box's new text; null while the person writes in the text box itself. */
export function removeFile(textArea, address) {
    return editorOf(textArea)?.removeFile(address) ?? null;
}

/** Puts what was typed up to now in the text box. */
export function flush(textArea) {
    editorOf(textArea)?.flush();
}

/** The HTML that a page shows for markdown, by the editor over textArea; null while the person writes in the text box itself or when the editor would lose some of it. */
export function readHtml(textArea, markdown) {
    return editorOf(textArea)?.html(markdown) ?? null;
}

/** The words of the link at the cursor of textArea and its address, or the selected words and an empty address. */
export async function readLink(textArea) {
    const editor = await editorFor(textArea);
    return editor ? editor.readLink() : { words: textArea.value.slice(textArea.selectionStart, textArea.selectionEnd).trim(), address: "" };
}

/** Puts a link in place of what readLink answered and returns the text box's new text. */
export async function setLink(textArea, link) {
    const editor = await editorFor(textArea);
    if (editor)
        return editor.setLink(link);

    textArea.focus();
    const { selectionStart: start, selectionEnd: end, value } = textArea;
    const selected = value.slice(start, end);
    const from = start + selected.length - selected.trimStart().length;
    const words = (link.words || link.address).replace(/[\\[\]]/g, "\\$&");
    replaceText(textArea, link.address ? `[${words}](<${link.address.replace(/[<>]/g, encodeURIComponent)}>)` : link.words, from, from + selected.trim().length);
    return textArea.value;
}

/** Applies the named format to the text selected in textArea and returns the text box's new text. */
export async function format(textArea, name) {
    const editor = await editorFor(textArea);
    if (editor)
        return editor.format(name);

    textArea.focus();
    if (name === "divider" || name === "table")
        replaceText(textArea, name === "table" ? TABLE : DIVIDER, textArea.selectionEnd, textArea.selectionEnd);
    else if (name === "codeBlock")
        fence(textArea);
    else if (LINE_STARTS[name])
        startLines(textArea, LINE_STARTS[name]);
    else
        wrap(textArea, WRAPS[name]);

    return textArea.value;
}

/** Changes the table the cursor of textArea is in as name says, and returns the text box's new text; null while the person writes in the text box itself. */
export function editTable(textArea, name) {
    return editorOf(textArea)?.format(name) ?? null;
}

/** Takes back the last change of the text of textArea, and returns the text box's new text. */
export function undo(textArea) {
    const editor = editorOf(textArea);
    if (editor)
        return editor.format("undo");

    textArea.focus();
    document.execCommand("undo");
    return textArea.value;
}

function wrap(textArea, mark) {
    if (mark === "`" && textArea.value.slice(textArea.selectionStart, textArea.selectionEnd).includes("\n"))
        fence(textArea);
    else
        surround(textArea, mark, mark);
}

function fence(textArea) {
    surround(textArea, "```\n", "\n```");
}

function surround(textArea, open, close) {
    const { selectionStart: start, selectionEnd: end, value } = textArea;
    const selected = value.slice(start, end);
    replaceText(textArea, open + selected + close, start, end);
    textArea.setSelectionRange(start + open.length, start + open.length + selected.length);
}

function startLines(textArea, { marker, prefix }) {
    const { selectionStart: start, selectionEnd: end, value } = textArea;
    const last = end > start && value[end - 1] === "\n" ? end - 1 : end;
    const from = value.lastIndexOf("\n", start - 1) + 1;
    const next = value.indexOf("\n", last);
    const to = next === -1 ? value.length : next;
    const lines = value.slice(from, to).split("\n");
    const isMarked = lines.every((line) => marker.test(line));
    const changed = lines.map((line, index) => (isMarked ? "" : prefix(index)) + line.replace(marker, ""));
    const text = changed.join("\n");
    replaceText(textArea, text, from, to);
    textArea.setSelectionRange(from, from + text.length);
}

/** Puts Markdown in place of what is typed in textArea from an @ or a / on, and returns the text box's new text. */
export function replaceTyped(textArea, markdown) {
    return editingOf(textArea).replaceTyped(markdown);
}

/** Types an @ or a / in textArea, which opens its menu, or closes the menu that is open, and returns the text box's new text. */
export async function typeSign(textArea, sign) {
    await editorFor(textArea);
    return editingOf(textArea).typeSign(sign);
}

/** Shows a box of the page at the cursor of textArea; null once none shows. */
export function showBox(textArea, box) {
    editingOf(textArea)?.showBox(box);
}

/** Lets the person choose files for the text of textArea. */
export function pickFiles(textArea) {
    editingOf(textArea)?.pickFiles();
}

/** Takes the files picked in source, a file input, for the text of textArea; whether it did, which it does not where no editing was started, none were picked, the text left the page or the page took them off source meanwhile. */
export async function offerFiles(textArea, source) {
    const editing = editingOf(textArea);
    const files = [...source.files];
    if (!editing || files.length === 0)
        return false;

    return await editing.offerExpected(files, () => {
        if (source.files[0] !== files[0])
            return false;

        source.value = "";
        return true;
    });
}

/** Puts Markdown, or nothing, where the file with key belongs in textArea, and returns the text box's new text; null when textArea is gone. */
export function putFile(textArea, key, markdown) {
    return editingOf(textArea)?.putFile(key, markdown) ?? null;
}

/** Shows the picture selected in textArea in size, and returns the text box's new text. */
export function setPictureSize(textArea, size) {
    return editingOf(textArea).setPictureSize(size);
}
