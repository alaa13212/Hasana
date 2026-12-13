const TOO_LARGE = 413;

/**
 * Sends the files picked in source, a file input, or last pasted into it, a text box, one after another, each as the body of a
 * request, and forgets them. A file over the size limit is not sent.
 */
export async function send(source, request) {
    const files = [...(source.pastedFiles ?? source.files ?? [])];
    source.pastedFiles = null;
    if (source.type === "file")
        source.value = "";

    const responses = [];
    for (const file of files)
        responses.push({ name: file.name, size: file.size, ...await sendOne(file, request) });

    return responses;
}

async function sendOne(file, { address, nameParameter, contentType, sizeLimit }) {
    if (file.size > sizeLimit)
        return { status: TOO_LARGE, body: "" };

    try {
        const response = await fetch(`${address}&${nameParameter}=${encodeURIComponent(file.name)}`, { method: "POST", headers: { "Content-Type": contentType }, body: file });
        return { status: response.status, body: await response.text() };
    } catch {
        return { status: 0, body: "" };
    }
}
