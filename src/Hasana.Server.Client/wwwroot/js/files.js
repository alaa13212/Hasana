const TOO_LARGE = 413;
/** How long a file may go without any of it being taken before it counts as not sent. */
const STALL_MS = 120000;

/** The files a text offered to send, by key. */
const offered = new Map();
let offeredCount = 0;

/** Keeps file until sendOffered sends it, and answers its key. */
export function offer(file) {
    const key = `file-${++offeredCount}`;
    offered.set(key, file);
    return key;
}

/** What offer kept under key: its name and size, with the key. */
export function describe(key) {
    const { name, size } = offered.get(key);
    return { key, name, size };
}

export function forget(key) {
    offered.delete(key);
}

/** Sends the file kept under key as send does, and forgets it. listener hears how many percent of it were sent. */
export async function sendOffered(key, request, listener) {
    const file = offered.get(key);
    offered.delete(key);
    let told = 0;
    return { name: file.name, size: file.size, ...await sendOne(file, request, percent => {
        if (percent === told)
            return;

        told = percent;
        listener.invokeMethodAsync("SentAsync", percent);
    }) };
}

/** Sends the files picked in source, a file input, one after another, each as the body of a request, and forgets them. A file over the size limit is not sent. */
export async function send(source, request) {
    const files = [...source.files];
    source.value = "";
    const responses = [];
    for (const file of files)
        responses.push({ name: file.name, size: file.size, ...await sendOne(file, request, () => {}) });

    return responses;
}

function sendOne(file, { address, nameParameter, contentType, sizeLimit, heldBackHeader }, onProgress) {
    if (file.size > sizeLimit)
        return { status: TOO_LARGE, body: "" };

    return new Promise(resolve => {
        const sending = new XMLHttpRequest();
        let stalling = 0;
        const wait = () => {
            clearTimeout(stalling);
            stalling = setTimeout(() => sending.abort(), STALL_MS);
        };
        sending.open("POST", `${address}&${nameParameter}=${encodeURIComponent(file.name)}`);
        sending.setRequestHeader("Content-Type", contentType);
        sending.upload.addEventListener("progress", ({ loaded, total }) => {
            wait();
            onProgress(total > 0 ? Math.floor(loaded * 100 / total) : 0);
        });
        sending.addEventListener("loadend", () => {
            clearTimeout(stalling);
            resolve({ status: sending.status, body: sending.responseText, isHeldBack: sending.getResponseHeader(heldBackHeader) !== null });
        });
        wait();
        sending.send(file);
    });
}
