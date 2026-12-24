const PICTURE = /\{\\pict\b/g;
/** The group that repeats a picture for older readers. */
const REPEATED = "{\\nonshppict";
const TYPES = { "\\pngblip": "image/png", "\\jpegblip": "image/jpeg" };
const CONTROL_WORD = /\\[a-z*]+-?\d* ?/gi;

/**
 * The pictures in RTF, in the order they stand, each as its type and bytes; null in place of one of a kind no browser shows. Word puts the bytes of
 * the pictures of a text there alone.
 */
export function wordPictures(rtf) {
    return [...rtf.matchAll(PICTURE)]
        .filter(({ index }) => !rtf.slice(Math.max(0, index - REPEATED.length - 2), index).trimEnd().endsWith(REPEATED))
        .map(({ index }) => pictureIn(ownTextAt(rtf, index)));
}

/** What the group that starts at start holds beside the groups within it. */
function ownTextAt(rtf, start) {
    const brace = /[{}]/g;
    brace.lastIndex = start + 1;
    let depth = 1;
    let from = start + 1;
    let text = "";
    for (let found = brace.exec(rtf); found; found = brace.exec(rtf)) {
        if (depth === 1)
            text += `${rtf.slice(from, found.index)}\n`;

        depth += found[0] === "{" ? 1 : -1;
        from = brace.lastIndex;
        if (depth === 0)
            break;
    }

    return text;
}

function pictureIn(text) {
    const type = Object.entries(TYPES).find(([word]) => text.includes(word))?.[1];
    const digits = text.replace(CONTROL_WORD, "").replace(/[^\da-f]/gi, "").match(/../g);
    return type && digits ? { type, bytes: Uint8Array.from(digits, pair => parseInt(pair, 16)) } : null;
}
