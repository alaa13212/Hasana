const WRAPS = { bold: "**", italic: "*", strikethrough: "~~", code: "`" };
const LINE_STARTS = {
    heading: { marker: /^#{1,6} /, prefix: () => "## " },
    bulletList: { marker: /^[-*+] /, prefix: () => "- " },
    orderedList: { marker: /^\d+\. /, prefix: (index) => `${index + 1}. ` },
    quote: { marker: /^> ?/, prefix: () => "> " },
};

/** Applies the named Markdown format to the text selected in textArea and returns the text box's new text. */
export function format(textArea, name) {
    textArea.focus();
    if (name === "link")
        addLink(textArea);
    else if (LINE_STARTS[name])
        startLines(textArea, LINE_STARTS[name]);
    else
        wrap(textArea, WRAPS[name]);

    return textArea.value;
}

function wrap(textArea, mark) {
    const { selectionStart: start, selectionEnd: end, value } = textArea;
    const selected = value.slice(start, end);
    const fence = mark === "`" && selected.includes("\n");
    const open = fence ? "```\n" : mark;
    const close = fence ? "\n```" : mark;
    textArea.setRangeText(open + selected + close, start, end, "preserve");
    textArea.setSelectionRange(start + open.length, start + open.length + selected.length);
}

function addLink(textArea) {
    const { selectionStart: start, selectionEnd: end, value } = textArea;
    const selected = value.slice(start, end);
    const address = "https://";
    textArea.setRangeText(`[${selected}](${address})`, start, end, "preserve");
    const from = start + 1 + selected.length + 2;
    if (selected)
        textArea.setSelectionRange(from, from + address.length);
    else
        textArea.setSelectionRange(start + 1, start + 1);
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

/** Puts text in place of what is selected in textArea, leaving the cursor after it, and returns the text box's new text. */
export function insert(textArea, text) {
    textArea.setRangeText(text, textArea.selectionStart, textArea.selectionEnd, "end");
    return textArea.value;
}

/**
 * Keeps pictures pasted into textArea and tells listener. A paste that also holds text pastes as usual.
 */
export function watchPastedImages(textArea, listener) {
    textArea.addEventListener("paste", (event) => {
        const images = [...(event.clipboardData?.files ?? [])].filter((file) => file.type.startsWith("image/"));
        if (images.length === 0 || event.clipboardData.types.includes("text/plain"))
            return;

        event.preventDefault();
        textArea.pastedFiles = images;
        listener.invokeMethodAsync("PastedAsync");
    });
}
