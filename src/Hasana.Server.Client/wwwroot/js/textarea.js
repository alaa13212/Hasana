import { editorOf, showText, startEditing } from "./editing.js";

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

/** Shows the Rich text of textArea formatted while it is written, as startEditing does. */
export function start(textArea, settings, listener) {
    return startEditing(textArea, settings, listener);
}

/** Shows the text of textArea again after the page changed it. */
export function show(textArea) {
    showText(textArea);
}

/** Asks again for each picture in the text that did not show. */
export function refreshPictures(textArea) {
    editorOf(textArea)?.refreshPictures();
}

/** The words of the link at the cursor of textArea and its address, or the selected words and an empty address. */
export function readLink(textArea) {
    const editor = editorOf(textArea);
    return editor ? editor.readLink() : { words: textArea.value.slice(textArea.selectionStart, textArea.selectionEnd), address: "" };
}

/** Puts a link in place of what readLink answered and returns the text box's new text. */
export function setLink(textArea, link) {
    const editor = editorOf(textArea);
    if (editor)
        return editor.setLink(link);

    textArea.focus();
    const words = (link.words || link.address).replace(/[\\[\]]/g, "\\$&");
    textArea.setRangeText(link.address ? `[${words}](<${link.address.replace(/[<>]/g, encodeURIComponent)}>)` : link.words, textArea.selectionStart, textArea.selectionEnd, "end");
    return textArea.value;
}

/** Applies the named format to the text selected in textArea and returns the text box's new text. */
export function format(textArea, name) {
    const editor = editorOf(textArea);
    if (editor)
        return editor.format(name);

    textArea.focus();
    if (name === "divider")
        textArea.setRangeText(DIVIDER, textArea.selectionEnd, textArea.selectionEnd, "end");
    else if (name === "codeBlock")
        fence(textArea);
    else if (LINE_STARTS[name])
        startLines(textArea, LINE_STARTS[name]);
    else
        wrap(textArea, WRAPS[name]);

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
    textArea.setRangeText(open + selected + close, start, end, "preserve");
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
    textArea.setRangeText(changed.join("\n"), from, to, "select");
}

/** Puts Markdown in place of what is selected in textArea, leaving the cursor after it, and returns the text box's new text. */
export function insert(textArea, markdown) {
    const editor = editorOf(textArea);
    if (editor)
        return editor.insert(markdown);

    const isInWord = /\S$/.test(textArea.value.slice(0, textArea.selectionStart));
    textArea.setRangeText((isInWord ? " " : "") + markdown, textArea.selectionStart, textArea.selectionEnd, "end");
    return textArea.value;
}

/**
 * Keeps pictures pasted into textArea and tells listener. A paste that also holds text pastes as usual.
 */
export function watchPastedImages(textArea, listener) {
    textArea.parentElement.addEventListener("paste", (event) => {
        const images = [...(event.clipboardData?.files ?? [])].filter((file) => file.type.startsWith("image/"));
        if (images.length === 0 || event.clipboardData.types.includes("text/plain"))
            return;

        event.preventDefault();
        event.stopPropagation();
        textArea.pastedFiles = images;
        listener.invokeMethodAsync("PastedAsync");
    }, { capture: true });
}
