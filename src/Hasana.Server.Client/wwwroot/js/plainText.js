/** Puts text in place of what stands from start to end in textArea, with the cursor after it; the browser can take it back where the person writes there. */
export function replaceText(textArea, text, start, end) {
    if (document.activeElement === textArea) {
        textArea.setSelectionRange(start, end);
        if (text === "" ? start === end || document.execCommand("delete") : document.execCommand("insertText", false, text))
            return;
    }

    textArea.setRangeText(text, start, end, "end");
}
