const TOO_LARGE = 413;
/** How long a file may go without any of it being taken before it counts as not sent. */
const STALL_MS = 120000;

/** The files a text offered to send, by key. */
const offered = new Map();
/** What stops each sending of picked files, by key. */
const sendings = new Map();
/** What sets the keys of this copy of the module apart from those of one loaded at another address. */
const COPY = new URL(import.meta.url).search;
let offeredCount = 0;

/** Keeps file until sendOffered sends it, and answers its key. */
export function offer(file) {
    const key = `file${COPY}-${++offeredCount}`;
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

/** Takes the files picked in source, a file input, off it, and describes each as it is kept for sendOffered. */
export function take(source) {
    const keys = [...source.files].map(offer);
    source.value = "";
    return keys.map(describe);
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

/** Sends the files picked in source, a file input, one after another, each as the body of a request, and forgets them. A file over the size limit is not sent, nor is one left once stop is called with this key. */
export async function send(source, request, key) {
    const files = [...source.files];
    source.value = "";
    const responses = [];
    const stopping = new AbortController();
    sendings.set(key, stopping);
    for (const file of files)
        responses.push({ name: file.name, size: file.size, ...await sendOne(file, request, () => {}, stopping.signal) });

    sendings.delete(key);
    return responses;
}

/** Stops the send with this key; nothing once it has ended. */
export function stop(key) {
    sendings.get(key)?.abort();
}

function sendOne(file, { address, nameParameter, contentType, sizeLimit, heldBackHeader }, onProgress, signal) {
    if (file.size > sizeLimit)
        return { status: TOO_LARGE, body: "" };

    if (signal?.aborted)
        return { status: 0, body: "" };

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
        signal?.addEventListener("abort", () => sending.abort(), { once: true });
        wait();
        sending.send(file);
    });
}
